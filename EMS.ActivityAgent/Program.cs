

using EMS.ActivityAgent;

using Microsoft.Extensions.DependencyInjection;

using Microsoft.Extensions.Hosting;

using Microsoft.Extensions.Logging;

// One executable, several modes:

//   (double-click the downloaded setup)  install for this Windows user, then connect

//   --background                          heartbeat loop (started at sign-in from HKCU\Run)

//   --enroll [--code <code>]              connect / re-connect this device

//   --uninstall [--quiet]                 remove agent, auto-start, shortcuts and credential

//   --status                              show connection state

//   --probe --config <file> --out <file> [--seconds N] [--interval N]

//                                         local diagnostic: run signal detection with a config

//                                         file and write the metadata snapshots to --out.

//                                         Sends nothing to the server.

var mode = args.FirstOrDefault(a => a is "--background" or "--enroll" or "--uninstall" or "--status" or "--probe")

    ?.ToLowerInvariant() ?? string.Empty;

string? codeArg = GetArgValue(args, "--code");

bool quiet = args.Any(a => a.Equals("--quiet", StringComparison.OrdinalIgnoreCase));

// --api https://api.example.com : set the server for a computer that already holds a

// credential (e.g. upgraded from the earlier agent build) without enrolling again.

string? apiArg = AgentEnvironment.NormalizeApiBaseUrl(GetArgValue(args, "--api"));

if (apiArg != null)

{

    var current = AgentEnvironment.LoadSettings();

    current.ApiBaseUrl = apiArg;

    AgentEnvironment.SaveSettings(current);

}

var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("PeopleHRSyncActivityAgent/1.0");

var tokenStorage = new DeviceTokenStorage();

var registration = new DeviceRegistrationService(httpClient, tokenStorage);

try

{

    switch (mode)

    {

        case "--background":

            RunBackground(args);

            return 0;

        case "--enroll":

            return await Enrollment.RunAsync(registration, tokenStorage, codeArg, interactive: codeArg == null)

                ? 0 : 1;

        case "--uninstall":

            if (!quiet && !AgentEnvironment.Confirm(

                    "Remove the PeopleHRSync Activity Agent from this computer?\n\n" +

                    "Activity tracking stops and this computer's device credential is deleted. " +

                    "Ask HR or your administrator to revoke the device in PeopleHRSync."))

            {

                return 1;

            }

            AgentInstaller.Uninstall();

            if (!quiet)

            {

                AgentEnvironment.ShowInfo("The PeopleHRSync Activity Agent has been removed.");

            }

            return 0;

        case "--probe":

            return await RunProbeAsync(

                GetArgValue(args, "--config"),

                GetArgValue(args, "--out"),

                int.TryParse(GetArgValue(args, "--seconds"), out var probeSeconds) ? probeSeconds : 20,

                int.TryParse(GetArgValue(args, "--interval"), out var probeInterval) ? probeInterval : 5);

        case "--status":

            var settings = AgentEnvironment.LoadSettings();

            AgentEnvironment.ShowInfo(

                $"Installed: {File.Exists(AgentEnvironment.InstalledExePath)}\n" +

                $"Device connected: {tokenStorage.HasToken}\n" +

                $"Server: {settings.ApiBaseUrl ?? "(not set)"}\n" +

                $"Log: {AgentEnvironment.LogPath}");

            return 0;

        default:

            // Setup: install (or update) for the current user, connect, start.

            AgentInstaller.Install();

            bool connected = tokenStorage.HasToken &&

                             AgentEnvironment.NormalizeApiBaseUrl(AgentEnvironment.LoadSettings().ApiBaseUrl) != null;

            if (codeArg != null)

            {

                connected = await Enrollment.RunAsync(registration, tokenStorage, codeArg, interactive: false);

            }

            else if (!connected)

            {

                connected = await Enrollment.RunAsync(registration, tokenStorage, null, interactive: true);

            }

            AgentInstaller.StartBackground();

            if (!quiet)

            {

                AgentEnvironment.ShowInfo(connected

                    ? "The PeopleHRSync Activity Agent is installed and running.\n\nIt starts automatically when you sign in to Windows."

                    : "The PeopleHRSync Activity Agent is installed, but this computer is not connected yet.\n\n" +

                      "Open Start menu > PeopleHRSync > 'Connect PeopleHRSync Activity Agent' and enter the code from My Profile > Activity Agent.");

            }

            return 0;

    }

}

catch (Exception ex)

{

    AgentEnvironment.Log("ERROR", $"Unhandled error in mode '{mode}': {ex}");

    if (!quiet && mode != "--background")

    {

        AgentEnvironment.ShowError($"Something went wrong: {ex.Message}\n\nLog: {AgentEnvironment.LogPath}");

    }

    return 1;

}

void RunBackground(string[] hostArgs)

{

    // One background agent per Windows session.

    using var mutex = new Mutex(true, AgentEnvironment.MutexName, out bool createdNew);

    if (!createdNew)

    {

        return;

    }

    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings

    {

        Args = Array.Empty<string>(),

        ContentRootPath = AppContext.BaseDirectory

    });

    builder.Logging.ClearProviders();

    builder.Services.AddSingleton(httpClient);

    builder.Services.AddSingleton(tokenStorage);

    builder.Services.AddSingleton<SignalCollector>();

    builder.Services.AddHostedService<Worker>();

    builder.Build().Run();

}

static async Task<int> RunProbeAsync(string? configPath, string? outPath, int seconds, int interval)

{

    if (string.IsNullOrWhiteSpace(configPath) || string.IsNullOrWhiteSpace(outPath) || !File.Exists(configPath))

    {

        return 2;

    }

    var config = System.Text.Json.JsonSerializer.Deserialize<AgentRemoteConfig>(

        File.ReadAllText(configPath),

        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new AgentRemoteConfig();

    using var collector = new SignalCollector();

    collector.Start(config);

    var output = new List<string>

    {

        System.Text.Json.JsonSerializer.Serialize(new { watchedFolders = collector.WatchedFolders.Count, apps = config.Applications.Count })

    };

    var end = DateTime.UtcNow.AddSeconds(Math.Clamp(seconds, 1, 600));

    while (DateTime.UtcNow < end)

    {

        await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(interval, 1, 60)));

        output.Add(System.Text.Json.JsonSerializer.Serialize(collector.TakeSnapshot()));

        File.WriteAllLines(outPath, output);

    }

    collector.Stop();

    return 0;

}

static string? GetArgValue(string[] values, string name)

{

    for (int i = 0; i < values.Length; i++)

    {

        if (values[i].Equals(name, StringComparison.OrdinalIgnoreCase))

        {

            return i + 1 < values.Length ? values[i + 1] : string.Empty;

        }

        if (values[i].StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))

        {

            return values[i][(name.Length + 1)..];

        }

    }

    return null;

}

