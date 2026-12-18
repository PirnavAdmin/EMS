using System.Diagnostics;

using Microsoft.Win32;

namespace EMS.ActivityAgent;

// Per-user install: %LOCALAPPDATA%\Programs, HKCU Run (starts at sign-in in the

// employee's own session), Apps & Features entry, Start menu shortcuts.

public static class AgentInstaller

{

    public static void Install()

    {

        StopOtherAgentProcesses();

        Directory.CreateDirectory(AgentEnvironment.InstallDirectory);

        if (!AgentEnvironment.IsRunningInstalledCopy)

        {

            File.Copy(AgentEnvironment.CurrentExePath, AgentEnvironment.InstalledExePath, overwrite: true);

        }

        string exe = AgentEnvironment.InstalledExePath;

        if (AgentEnvironment.TestRoot != null)

        {

            File.WriteAllText(

                Path.Combine(AgentEnvironment.InstallDirectory, AgentEnvironment.TestMarkerFile),

                AgentEnvironment.TestRoot);

        }

        using (var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))

        {

            run.SetValue(AgentEnvironment.RunValueName, $"\"{exe}\" --background");

        }

        using (var uninstall = Registry.CurrentUser.CreateSubKey(AgentEnvironment.UninstallKeyPath))

        {

            uninstall.SetValue("DisplayName", AgentEnvironment.ProductName);

            uninstall.SetValue("DisplayVersion", typeof(AgentInstaller).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

            uninstall.SetValue("Publisher", "PeopleHRSync");

            uninstall.SetValue("InstallLocation", AgentEnvironment.InstallDirectory);

            uninstall.SetValue("DisplayIcon", exe);

            uninstall.SetValue("UninstallString", $"\"{exe}\" --uninstall");

            uninstall.SetValue("QuietUninstallString", $"\"{exe}\" --uninstall --quiet");

            uninstall.SetValue("NoModify", 1, RegistryValueKind.DWord);

            uninstall.SetValue("NoRepair", 1, RegistryValueKind.DWord);

            uninstall.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);

        }

        CreateShortcuts(exe);

        AgentEnvironment.Log("INFO", $"Installed to {AgentEnvironment.InstallDirectory}.");

    }

    public static void StartBackground()

    {

        Process.Start(new ProcessStartInfo

        {

            FileName = AgentEnvironment.InstalledExePath,

            Arguments = "--background",

            UseShellExecute = false,

            WorkingDirectory = AgentEnvironment.InstallDirectory

        });

    }

    public static void Uninstall(bool removeData = true)

    {

        StopOtherAgentProcesses();

        using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true))

        {

            run?.DeleteValue(AgentEnvironment.RunValueName, throwOnMissingValue: false);

        }

        Registry.CurrentUser.DeleteSubKeyTree(AgentEnvironment.UninstallKeyPath, throwOnMissingSubKey: false);

        foreach (var shortcut in ShortcutPaths())

        {

            TryDelete(shortcut);

        }

        TryDeleteDirectory(Path.GetDirectoryName(ShortcutPaths().First()));

        // Removes the DPAPI device credential and local settings/logs.

        if (removeData)

        {

            TryDeleteDirectory(AgentEnvironment.DataDirectory);

        }

        // A running exe cannot delete itself: remove the install folder after exit.

        if (Directory.Exists(AgentEnvironment.InstallDirectory))

        {

            Process.Start(new ProcessStartInfo

            {

                FileName = "cmd.exe",

                Arguments = $"/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{AgentEnvironment.InstallDirectory}\"",

                CreateNoWindow = true,

                UseShellExecute = false

            });

        }

    }

    public static void StopOtherAgentProcesses()

    {

        int self = Environment.ProcessId;

        string installed = Path.GetFullPath(AgentEnvironment.InstalledExePath);

        foreach (var name in new[] { "PeopleHRSyncAgent", "PeopleHRSyncAgentSetup" })

        {

            foreach (var process in Process.GetProcessesByName(name))

            {

                try

                {

                    // Only this installation's background agent in this Windows session.

                    if (process.Id != self &&

                        process.SessionId == Process.GetCurrentProcess().SessionId &&

                        string.Equals(process.MainModule?.FileName, installed, StringComparison.OrdinalIgnoreCase))

                    {

                        process.Kill();

                        process.WaitForExit(5000);

                    }

                }

                catch

                {

                    // Already exited or not ours.

                }

                finally

                {

                    process.Dispose();

                }

            }

        }

    }

    private static IEnumerable<string> ShortcutPaths()

    {

        string folder = Path.Combine(

            Environment.GetFolderPath(Environment.SpecialFolder.Programs),

            AgentEnvironment.ShortcutFolderName);

        yield return Path.Combine(folder, "Connect PeopleHRSync Activity Agent.lnk");

        yield return Path.Combine(folder, "Uninstall PeopleHRSync Activity Agent.lnk");

    }

    private static void CreateShortcuts(string exe)

    {

        try

        {

            var paths = ShortcutPaths().ToArray();

            Directory.CreateDirectory(Path.GetDirectoryName(paths[0])!);

            var shellType = Type.GetTypeFromProgID("WScript.Shell");

            if (shellType == null)

            {

                return;

            }

            dynamic shell = Activator.CreateInstance(shellType)!;

            foreach (var (path, args) in new[] { (paths[0], "--enroll"), (paths[1], "--uninstall") })

            {

                dynamic link = shell.CreateShortcut(path);

                link.TargetPath = exe;

                link.Arguments = args;

                link.WorkingDirectory = AgentEnvironment.InstallDirectory;

                link.IconLocation = exe + ",0";

                link.Save();

            }

        }

        catch (Exception ex)

        {

            // Shortcuts are a convenience; install still succeeds without them.

            AgentEnvironment.Log("WARN", $"Start menu shortcuts not created: {ex.Message}");

        }

    }

    private static void TryDelete(string path)

    {

        try { if (File.Exists(path)) File.Delete(path); } catch { }

    }

    private static void TryDeleteDirectory(string? path)

    {

        try { if (path != null && Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }

    }

}

