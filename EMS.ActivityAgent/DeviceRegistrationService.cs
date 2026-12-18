

using System.Net.Http;

using System.Net.Http.Json;

using System.Text;

using System.Text.Json;

namespace EMS.ActivityAgent;

public class DeviceRegistrationService(HttpClient httpClient, DeviceTokenStorage tokenStorage)

{

    public sealed record RegistrationResult(bool Success, string Message);

    // The PeopleHRSync page shows a connection code: "PHS1.<base64url(api origin)>.<one-time token>".

    // A plain token is also accepted when the API address is already configured.

    public static bool TryParseConnectionCode(

        string? input,

        out string? apiBaseUrl,

        out string token)

    {

        apiBaseUrl = null;

        token = (input ?? string.Empty).Trim();

        if (token.StartsWith("PHS1.", StringComparison.Ordinal))

        {

            var parts = token.Split('.');

            if (parts.Length != 3)

            {

                return false;

            }

            try

            {

                var b64 = parts[1].Replace('-', '+').Replace('_', '/');

                b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');

                apiBaseUrl = AgentEnvironment.NormalizeApiBaseUrl(

                    Encoding.UTF8.GetString(Convert.FromBase64String(b64)));

            }

            catch

            {

                return false;

            }

            token = parts[2];

            return apiBaseUrl != null && token.Length >= 20;

        }

        return token.Length >= 20;

    }

    public async Task<RegistrationResult> RegisterAsync(

        string apiBaseUrl,

        string enrollmentToken,

        CancellationToken cancellationToken)

    {

        var request = new

        {

            EnrollmentToken = enrollmentToken,

            DeviceName = Environment.MachineName

        };

        try

        {

            using var response = await httpClient.PostAsJsonAsync(

                $"{apiBaseUrl.TrimEnd('/')}/api/Monitoring/devices/register",

                request,

                cancellationToken);

            string body = await response.Content.ReadAsStringAsync(cancellationToken);

            string? serverMessage = null;

            string? deviceToken = null;

            try

            {

                using var json = JsonDocument.Parse(body);

                if (json.RootElement.TryGetProperty("message", out var message))

                    serverMessage = message.GetString();

                if (json.RootElement.TryGetProperty("deviceToken", out var tokenElement))

                    deviceToken = tokenElement.GetString();

            }

            catch (JsonException)

            {

                // Non-JSON error page (proxy, gateway).

            }

            if (!response.IsSuccessStatusCode || string.IsNullOrWhiteSpace(deviceToken))

            {

                AgentEnvironment.Log("ERROR", $"Registration failed. HTTP {(int)response.StatusCode}.");

                return new RegistrationResult(false,

                    serverMessage ?? $"Registration failed (HTTP {(int)response.StatusCode}).");

            }

            // Device credential is stored only with Windows DPAPI (current user).

            tokenStorage.SaveToken(deviceToken);

            AgentEnvironment.Log("INFO", "Device registered successfully.");

            return new RegistrationResult(true, serverMessage ?? "Device registered successfully.");

        }

        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)

        {

            AgentEnvironment.Log("ERROR", $"Registration network error: {ex.Message}");

            return new RegistrationResult(false,

                "Could not reach the PeopleHRSync server. Check your internet connection and try again.");

        }

    }

}

