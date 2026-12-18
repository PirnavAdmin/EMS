namespace EMS.ActivityAgent;

// Connects this computer using the one-time code shown in

// PeopleHRSync > My Profile > Activity Agent. The code expires after 10 minutes

// and works once; the device credential returned is stored with DPAPI.

public static class Enrollment

{

    public static async Task<bool> RunAsync(

        DeviceRegistrationService registration,

        DeviceTokenStorage tokenStorage,

        string? code,

        bool interactive)

    {

        bool consoleOpened = false;

        try

        {

            if (interactive)

            {

                consoleOpened = AgentEnvironment.AllocConsole();

                Console.Title = "Connect PeopleHRSync Activity Agent";

                Console.WriteLine("PeopleHRSync Activity Agent");

                Console.WriteLine("===========================");

                Console.WriteLine();

                Console.WriteLine("1. Sign in to PeopleHRSync in your browser.");

                Console.WriteLine("2. Open My Profile > Activity Agent and click 'Connect This Device'.");

                Console.WriteLine("3. Click 'Copy Code', then paste it here (right-click pastes) and press Enter.");

                Console.WriteLine();

            }

            for (int attempt = 1; attempt <= 3; attempt++)

            {

                string? input = code;

                if (interactive)

                {

                    Console.Write("Connection code: ");

                    input = Console.ReadLine();

                    if (string.IsNullOrWhiteSpace(input))

                    {

                        Console.WriteLine("No code entered. You can connect later from Start menu > PeopleHRSync.");

                        Pause();

                        return false;

                    }

                }

                if (!DeviceRegistrationService.TryParseConnectionCode(input, out var apiFromCode, out var token))

                {

                    Report(interactive, "That code is not valid. Copy the full code from PeopleHRSync and try again.");

                    if (!interactive) return false;

                    continue;

                }

                var settings = AgentEnvironment.LoadSettings();

                string? apiBaseUrl = apiFromCode ?? AgentEnvironment.NormalizeApiBaseUrl(settings.ApiBaseUrl);

                if (apiBaseUrl == null)

                {

                    Report(interactive, "The PeopleHRSync server address is unknown. Use the full code (starting with PHS1.) from PeopleHRSync.");

                    if (!interactive) return false;

                    continue;

                }

                if (interactive)

                {

                    Console.WriteLine($"Connecting to {apiBaseUrl} ...");

                }

                // Replace any old credential only after the new registration succeeds.

                var result = await registration.RegisterAsync(apiBaseUrl, token, CancellationToken.None);

                if (result.Success)

                {

                    settings.ApiBaseUrl = apiBaseUrl;

                    AgentEnvironment.SaveSettings(settings);

                    if (interactive)

                    {

                        Console.WriteLine();

                        Console.WriteLine("Connected. This computer is now registered with PeopleHRSync.");

                        Pause();

                    }

                    return true;

                }

                Report(interactive, result.Message +

                    " If the code has expired or was already used, generate a new one in PeopleHRSync.");

                if (!interactive) return false;

            }

            Pause();

            return false;

        }

        finally

        {

            if (consoleOpened)

            {

                AgentEnvironment.FreeConsole();

            }

        }

    }

    private static void Report(bool interactive, string message)

    {

        AgentEnvironment.Log("WARN", message);

        if (interactive)

        {

            Console.WriteLine(message);

            Console.WriteLine();

        }

    }

    private static void Pause()

    {

        try

        {

            Console.WriteLine("Press Enter to close this window.");

            Console.ReadLine();

        }

        catch

        {

            // No console attached.

        }

    }

}

