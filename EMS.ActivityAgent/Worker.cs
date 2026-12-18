
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Hosting;

namespace EMS.ActivityAgent;

// Background loop, running in the employee's own Windows session (started from HKCU\Run).
// Sends only inactivity data: seconds since last keyboard/mouse input and an
// "Active"/"Idle" status. No keystrokes, window titles, screenshots or content.
//
// Attendance-based: the agent reads no activity and sends no heartbeat until the server
// confirms a valid attendance.
public class Worker(
    HttpClient httpClient,
    DeviceTokenStorage tokenStorage,
    SignalCollector collector) : BackgroundService
{
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ConfigRefresh = TimeSpan.FromMinutes(5);

    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions =
        new() { PropertyNameCaseInsensitive = true };

    private DateTime _configFetchedUtc = DateTime.MinValue;

    private static string ConfigCachePath =>
        Path.Combine(AgentEnvironment.DataDirectory, "agent-config.json");

    private async Task<AgentRemoteConfig> FetchConfigAsync(
        string apiBaseUrl,
        string deviceToken,
        CancellationToken token)
    {
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{apiBaseUrl}/api/Monitoring/device/config");

            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", deviceToken);

            using var response = await httpClient.SendAsync(request, token);

            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync(token);

                var config =
                    System.Text.Json.JsonSerializer.Deserialize<AgentRemoteConfig>(
                        json, JsonOptions) ?? new AgentRemoteConfig();

                try
                {
                    Directory.CreateDirectory(AgentEnvironment.DataDirectory);
                    File.WriteAllText(ConfigCachePath, json);
                }
                catch
                {
                    // Cache is optional.
                }

                return config;
            }

            AgentEnvironment.Log(
                "WARN",
                $"Agent configuration unavailable (HTTP {(int)response.StatusCode}); using the last known configuration.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            AgentEnvironment.Log(
                "WARN",
                $"Agent configuration could not be loaded ({ex.GetType().Name}); using the last known configuration.");
        }

        try
        {
            if (File.Exists(ConfigCachePath))
            {
                return System.Text.Json.JsonSerializer.Deserialize<AgentRemoteConfig>(
                    File.ReadAllText(ConfigCachePath), JsonOptions)
                    ?? new AgentRemoteConfig();
            }
        }
        catch
        {
            // Corrupt cache: fall through.
        }

        return new AgentRemoteConfig();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        AgentEnvironment.Log("INFO", "Activity Agent background process started.");

        int failures = 0;
        bool waitingLogged = false;

        bool monitoring = false;
        string? lastReason = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            var settings = AgentEnvironment.LoadSettings();

            var interval = TimeSpan.FromSeconds(
                settings.HeartbeatIntervalSeconds);

            string? deviceToken = tokenStorage.ReadToken();

            string? apiBaseUrl =
                AgentEnvironment.NormalizeApiBaseUrl(settings.ApiBaseUrl);

            if (string.IsNullOrWhiteSpace(deviceToken) || apiBaseUrl == null)
            {
                if (!waitingLogged)
                {
                    AgentEnvironment.Log(
                        "WARN",
                        "Device is not connected. Open 'Connect PeopleHRSync Activity Agent' and enter the code from PeopleHRSync.");

                    waitingLogged = true;
                }

                await DelaySafe(TimeSpan.FromSeconds(30), stoppingToken);
                continue;
            }

            waitingLogged = false;
            TimeSpan delay = interval;

            try
            {
                if (!monitoring)
                {
                    using var stateRequest = new HttpRequestMessage(
                        HttpMethod.Get,
                        $"{apiBaseUrl}/api/Monitoring/device/attendance-state");

                    stateRequest.Headers.Authorization =
                        new AuthenticationHeaderValue("Bearer", deviceToken);

                    using var stateResponse =
                        await httpClient.SendAsync(stateRequest, stoppingToken);

                    if (stateResponse.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        AgentEnvironment.Log(
                            "ERROR",
                            "Device authorization was rejected (revoked or employee inactive). The device must be connected again from PeopleHRSync.");

                        tokenStorage.DeleteToken();
                        failures = 0;

                        await DelaySafe(TimeSpan.FromSeconds(30), stoppingToken);
                        continue;
                    }

                    if (!stateResponse.IsSuccessStatusCode)
                    {
                        failures++;
                        delay = Backoff(interval, failures);

                        AgentEnvironment.Log(
                            "WARN",
                            $"Attendance state unavailable (HTTP {(int)stateResponse.StatusCode}). Monitoring stays off; retrying in {delay.TotalSeconds:0}s.");

                        await DelaySafe(delay, stoppingToken);
                        continue;
                    }

                    if (failures > 0)
                    {
                        AgentEnvironment.Log("INFO", "Connection restored.");
                    }

                    failures = 0;

                    var (enabled, reason) = ReadMonitoring(
                        await stateResponse.Content.ReadAsStringAsync(stoppingToken));

                    if (!enabled)
                    {
                        if (reason != lastReason)
                        {
                            AgentEnvironment.Log(
                                "INFO",
                                $"Monitoring is off ({reason}). Waiting for a valid check-in.");

                            lastReason = reason;
                        }

                        await DelaySafe(interval, stoppingToken);
                        continue;
                    }

                    AgentEnvironment.Log(
                        "INFO",
                        "Checked in: activity monitoring started.");

                    monitoring = true;
                    lastReason = reason;

                    var config = await FetchConfigAsync(
                        apiBaseUrl, deviceToken, stoppingToken);

                    _configFetchedUtc = DateTime.UtcNow;

                    collector.Start(config);

                    AgentEnvironment.Log(
                        "INFO",
                        $"Signal detection started ({config.Applications.Count} allowlisted apps, {collector.WatchedFolders.Count} work folder(s)).");
                }
                else if (collector.IsRunning &&
                         DateTime.UtcNow - _configFetchedUtc > ConfigRefresh)
                {
                    var config = await FetchConfigAsync(
                        apiBaseUrl, deviceToken, stoppingToken);

                    _configFetchedUtc = DateTime.UtcNow;

                    if (config.ConfigVersion != collector.ConfigVersion)
                    {
                        collector.Apply(config);

                        AgentEnvironment.Log(
                            "INFO",
                            "Agent configuration updated.");
                    }
                }

                // -------------------------------------------------
                // IDLE DETECTION
                // -------------------------------------------------

                int idleSeconds = Math.Max(
                    0,
                    IdleTimeDetector.GetIdleSeconds());

                int thresholdSeconds =
                    collector.IdleThresholdSeconds ??
                    settings.IdleThresholdMinutes * 60;

                bool isIdle = idleSeconds >= thresholdSeconds;

                // Diagnostic logging: duration and classification only.
                AgentEnvironment.Log(
                    "INFO",
                    $"IDLE DEBUG | IdleSeconds={idleSeconds} | " +
                    $"ThresholdSeconds={thresholdSeconds} | " +
                    $"IdleMinutes={idleSeconds / 60} | " +
                    $"Status={(isIdle ? "Idle" : "Active")}");

                var heartbeat = new
                {
                    ActiveWindow = isIdle ? "Idle" : "Active",
                    IdleMinutes = idleSeconds / 60,
                    IdleSeconds = idleSeconds,
                    LastActiveTime = DateTime.UtcNow.AddSeconds(-idleSeconds),

                    // Metadata-only summary.
                    Signals = collector.TakeSnapshot()
                };

                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"{apiBaseUrl}/api/Monitoring/device-heartbeat");

                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", deviceToken);

                request.Content = JsonContent.Create(heartbeat);

                using var response =
                    await httpClient.SendAsync(request, stoppingToken);

                if (response.IsSuccessStatusCode)
                {
                    if (failures > 0)
                    {
                        AgentEnvironment.Log(
                            "INFO",
                            "Connection restored.");
                    }

                    failures = 0;

                    var (enabled, reason) = ReadMonitoring(
                        await response.Content.ReadAsStringAsync(stoppingToken));

                    if (!enabled)
                    {
                        AgentEnvironment.Log(
                            "INFO",
                            $"Activity monitoring stopped ({reason}).");

                        monitoring = false;
                        lastReason = reason;
                    }
                }
                else if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    AgentEnvironment.Log(
                        "ERROR",
                        "Device authorization was rejected (revoked or employee inactive). The device must be connected again from PeopleHRSync.");

                    tokenStorage.DeleteToken();
                    failures = 0;
                    monitoring = false;
                    delay = TimeSpan.FromSeconds(30);
                }
                else
                {
                    monitoring = false;
                    failures++;

                    delay = Backoff(interval, failures);

                    AgentEnvironment.Log(
                        "WARN",
                        $"Heartbeat failed with HTTP {(int)response.StatusCode}. Retrying in {delay.TotalSeconds:0}s.");
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                monitoring = false;
                failures++;

                delay = Backoff(interval, failures);

                if (failures == 1 || failures % 10 == 0)
                {
                    AgentEnvironment.Log(
                        "WARN",
                        $"Heartbeat could not be sent ({ex.GetType().Name}: {ex.Message}). Retrying in {delay.TotalSeconds:0}s.");
                }
            }

            // Stop detection immediately when monitoring is disabled.
            if (!monitoring && collector.IsRunning)
            {
                collector.Stop();

                AgentEnvironment.Log(
                    "INFO",
                    "Signal detection stopped.");
            }

            await DelaySafe(delay, stoppingToken);
        }

        collector.Stop();

        AgentEnvironment.Log(
            "INFO",
            "Activity Agent background process stopped.");
    }

    private static (bool enabled, string reason) ReadMonitoring(string json)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);

            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (!property.NameEquals("monitoring") ||
                    property.Value.ValueKind != System.Text.Json.JsonValueKind.Object)
                {
                    continue;
                }

                bool enabled =
                    property.Value.TryGetProperty("enabled", out var e) &&
                    e.ValueKind == System.Text.Json.JsonValueKind.True;

                string reason =
                    property.Value.TryGetProperty("reason", out var r) &&
                    r.ValueKind == System.Text.Json.JsonValueKind.String
                        ? r.GetString() ?? "Unknown"
                        : "Unknown";

                return (enabled, reason);
            }
        }
        catch
        {
            // Not JSON / unexpected shape.
        }

        return (false, "Unknown");
    }

    private static TimeSpan Backoff(TimeSpan interval, int failures)
    {
        double seconds =
            interval.TotalSeconds *
            Math.Pow(2, Math.Min(failures - 1, 4));

        return TimeSpan.FromSeconds(
            Math.Min(seconds, MaxBackoff.TotalSeconds));
    }

    private static async Task DelaySafe(
        TimeSpan delay,
        CancellationToken token)
    {
        try
        {
            await Task.Delay(delay, token);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
