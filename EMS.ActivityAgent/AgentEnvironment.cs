using System.Runtime.InteropServices;

using System.Text;

using System.Text.Json;

namespace EMS.ActivityAgent;

// Paths, settings and small Win32 helpers shared by every mode.

public static class AgentEnvironment

{

    public const string ProductName = "PeopleHRSync Activity Agent";

    public const string ExeName = "PeopleHRSyncAgent.exe";

    // Testing only: PHRSYNC_AGENT_TEST_ROOT=<folder> isolates every file, registry value,

    // shortcut and lock so a test install never touches a real agent on the same account.

    // A test install also writes test-root.txt beside the installed exe, so the copy

    // started at sign-in (no environment variable) stays in the same sandbox.

    public const string TestMarkerFile = "test-root.txt";

    public static string? TestRoot { get; } = ResolveTestRoot();

    private static string? ResolveTestRoot()

    {

        var fromEnv = Environment.GetEnvironmentVariable("PHRSYNC_AGENT_TEST_ROOT");

        if (!string.IsNullOrWhiteSpace(fromEnv))

        {

            return Path.GetFullPath(fromEnv);

        }

        try

        {

            var marker = Path.Combine(AppContext.BaseDirectory, TestMarkerFile);

            if (File.Exists(marker))

            {

                var root = File.ReadAllText(marker).Trim();

                return string.IsNullOrWhiteSpace(root) ? null : Path.GetFullPath(root);

            }

        }

        catch

        {

            // No marker: normal install.

        }

        return null;

    }

    private static string Suffix => TestRoot == null ? string.Empty : "_Test";

    public static string RunValueName => "PeopleHRSyncActivityAgent" + Suffix;

    public static string UninstallKeyPath =>

        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PeopleHRSyncActivityAgent" + Suffix;

    public static string ShortcutFolderName => TestRoot == null ? "PeopleHRSync" : "PeopleHRSync (Test)";

    public static string MutexName => @"Local\PeopleHRSyncActivityAgent" + Suffix;

    // Per-user data (DPAPI token, settings, log). Same folder the original agent used.

    public static string DataDirectory { get; } = TestRoot != null

        ? Path.Combine(TestRoot, "Data")

        : Path.Combine(

            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),

            "PeopleHRSync", "ActivityAgent");

    // Per-user install location; no administrator rights required.

    public static string InstallDirectory { get; } = TestRoot != null

        ? Path.Combine(TestRoot, "Program")

        : Path.Combine(

            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),

            "Programs", "PeopleHRSync Activity Agent");

    public static string InstalledExePath => Path.Combine(InstallDirectory, ExeName);

    public static string SettingsPath => Path.Combine(DataDirectory, "agent.json");

    public static string LogPath => Path.Combine(DataDirectory, "agent.log");

    public static string CurrentExePath =>

        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, ExeName);

    public static bool IsRunningInstalledCopy =>

        string.Equals(

            Path.GetFullPath(CurrentExePath),

            Path.GetFullPath(InstalledExePath),

            StringComparison.OrdinalIgnoreCase);

    // ---------- settings ----------

    public sealed class AgentSettings

    {

        public string? ApiBaseUrl { get; set; }

        public int IdleThresholdMinutes { get; set; } = 5;

        public int HeartbeatIntervalSeconds { get; set; } = 60;

    }

    public static AgentSettings LoadSettings()

    {

        try

        {

            if (File.Exists(SettingsPath))

            {

                var settings = JsonSerializer.Deserialize<AgentSettings>(

                    File.ReadAllText(SettingsPath));

                if (settings != null)

                {

                    settings.IdleThresholdMinutes = Math.Clamp(settings.IdleThresholdMinutes, 1, 60);

                    settings.HeartbeatIntervalSeconds = Math.Clamp(settings.HeartbeatIntervalSeconds, 15, 300);

                    return settings;

                }

            }

        }

        catch

        {

            // Fall back to defaults.

        }

        return new AgentSettings();

    }

    public static void SaveSettings(AgentSettings settings)

    {

        Directory.CreateDirectory(DataDirectory);

        File.WriteAllText(

            SettingsPath,

            JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));

    }

    // Accepts https URLs, or http only for localhost (development).

    public static string? NormalizeApiBaseUrl(string? value)

    {

        if (string.IsNullOrWhiteSpace(value) ||

            !Uri.TryCreate(value.Trim().TrimEnd('/'), UriKind.Absolute, out var uri))

        {

            return null;

        }

        bool secure = uri.Scheme == Uri.UriSchemeHttps;

        bool localHttp = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;

        if (!secure && !localHttp)

        {

            return null;

        }

        var text = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');

        // The app gives the API origin; strip a trailing /api if someone pastes it.

        return text.EndsWith("/api", StringComparison.OrdinalIgnoreCase)

            ? text[..^4]

            : text;

    }

    // ---------- logging ----------

    private static readonly object LogLock = new();

    public static void Log(string level, string message)

    {

        try

        {

            lock (LogLock)

            {

                Directory.CreateDirectory(DataDirectory);

                var info = new FileInfo(LogPath);

                if (info.Exists && info.Length > 1_000_000)

                {

                    File.Copy(LogPath, LogPath + ".1", overwrite: true);

                    File.WriteAllText(LogPath, string.Empty);

                }

                File.AppendAllText(

                    LogPath,

                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}",

                    Encoding.UTF8);

            }

        }

        catch

        {

            // Logging must never stop the agent.

        }

    }

    // ---------- Win32 UI helpers (no WinForms runtime needed) ----------

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]

    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    [DllImport("kernel32.dll")]

    public static extern bool AllocConsole();

    [DllImport("kernel32.dll")]

    public static extern bool FreeConsole();

    public static void ShowInfo(string text) => MessageBoxW(IntPtr.Zero, text, ProductName, 0x40);

    public static void ShowError(string text) => MessageBoxW(IntPtr.Zero, text, ProductName, 0x10);

    public static bool Confirm(string text) =>

        MessageBoxW(IntPtr.Zero, text, ProductName, 0x24) == 6; // MB_YESNO | MB_ICONQUESTION -> IDYES

}

