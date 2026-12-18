using System.Runtime.InteropServices;

using Microsoft.Win32;

namespace EMS.ActivityAgent;

// Windows sources for multi-signal detection. Read-only, metadata only:

//   * foreground window -> owning process id (no window title is read)

//   * process list (exe name + parent id) via Toolhelp32

//   * Core Audio session state per process (active / inactive; no audio data)

//   * microphone "in use now" flag from the Windows privacy store (timestamps only)

public static class WindowsSignals

{

    // ---------------- foreground ----------------

    [DllImport("user32.dll")]

    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]

    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    public static int ForegroundProcessId()

    {

        var hwnd = GetForegroundWindow();

        if (hwnd == IntPtr.Zero)

        {

            return 0;

        }

        GetWindowThreadProcessId(hwnd, out uint pid);

        return (int)pid;

    }

    // ---------------- process table (Toolhelp32) ----------------

    private const uint TH32CS_SNAPPROCESS = 0x00000002;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]

    private struct PROCESSENTRY32W

    {

        public uint dwSize;

        public uint cntUsage;

        public uint th32ProcessID;

        public IntPtr th32DefaultHeapID;

        public uint th32ModuleID;

        public uint cntThreads;

        public uint th32ParentProcessID;

        public int pcPriClassBase;

        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]

        public string szExeFile;

    }

    [DllImport("kernel32.dll", SetLastError = true)]

    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]

    private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]

    private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true)]

    private static extern bool CloseHandle(IntPtr hObject);

    public static List<ProcessEntry> ProcessTable()

    {

        var result = new List<ProcessEntry>(512);

        var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);

        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))

        {

            return result;

        }

        try

        {

            var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };

            if (Process32FirstW(snapshot, ref entry))

            {

                do

                {

                    result.Add(new ProcessEntry((int)entry.th32ProcessID, (int)entry.th32ParentProcessID, entry.szExeFile ?? string.Empty));

                    entry.dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>();

                }

                while (Process32NextW(snapshot, ref entry));

            }

        }

        finally

        {

            CloseHandle(snapshot);

        }

        return result;

    }

    // ---------------- Core Audio sessions ----------------

    private enum EDataFlow { eRender = 0, eCapture = 1 }

    private const int DEVICE_STATE_ACTIVE = 0x1;

    private const int CLSCTX_ALL = 23;

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]

    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]

    private interface IMMDeviceEnumerator

    {

        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);

    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]

    private interface IMMDeviceCollection

    {

        [PreserveSig] int GetCount(out uint pcDevices);

        [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);

    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]

    private interface IMMDevice

    {

        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]

    private interface IAudioSessionManager2

    {

        // IAudioSessionManager

        [PreserveSig] int GetAudioSessionControl(IntPtr audioSessionGuid, uint streamFlags, out IntPtr sessionControl);

        [PreserveSig] int GetSimpleAudioVolume(IntPtr audioSessionGuid, uint streamFlags, out IntPtr audioVolume);

        // IAudioSessionManager2

        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);

    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]

    private interface IAudioSessionEnumerator

    {

        [PreserveSig] int GetCount(out int sessionCount);

        [PreserveSig] int GetSession(int sessionCount, out IAudioSessionControl2 session);

    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]

    private interface IAudioSessionControl2

    {

        // IAudioSessionControl

        [PreserveSig] int GetState(out int state);

        [PreserveSig] int GetDisplayName(out IntPtr name);

        [PreserveSig] int SetDisplayName(IntPtr value, IntPtr eventContext);

        [PreserveSig] int GetIconPath(out IntPtr path);

        [PreserveSig] int SetIconPath(IntPtr value, IntPtr eventContext);

        [PreserveSig] int GetGroupingParam(out Guid groupingParam);

        [PreserveSig] int SetGroupingParam(ref Guid groupingParam, IntPtr eventContext);

        [PreserveSig] int RegisterAudioSessionNotification(IntPtr newNotifications);

        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr newNotifications);

        // IAudioSessionControl2

        [PreserveSig] int GetSessionIdentifier(out IntPtr retVal);

        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr retVal);

        [PreserveSig] int GetProcessId(out uint retVal);

    }

    private const int AudioSessionStateActive = 1;

    // Process ids with an ACTIVE audio session (render = playing, capture = microphone).

    public static HashSet<int> ActiveAudioSessionPids(bool capture)

    {

        var pids = new HashSet<int>();

        IMMDeviceEnumerator? enumerator = null;

        try

        {

            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();

            if (enumerator.EnumAudioEndpoints(capture ? EDataFlow.eCapture : EDataFlow.eRender, DEVICE_STATE_ACTIVE, out var devices) != 0)

            {

                return pids;

            }

            try

            {

                devices.GetCount(out uint count);

                for (uint i = 0; i < count; i++)

                {

                    if (devices.Item(i, out var device) != 0) continue;

                    try

                    {

                        var iid = typeof(IAudioSessionManager2).GUID;

                        if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var managerObj) != 0) continue;

                        var manager = (IAudioSessionManager2)managerObj;

                        try

                        {

                            if (manager.GetSessionEnumerator(out var sessions) != 0) continue;

                            try

                            {

                                sessions.GetCount(out int sessionCount);

                                for (int s = 0; s < sessionCount; s++)

                                {

                                    if (sessions.GetSession(s, out var session) != 0) continue;

                                    try

                                    {

                                        if (session.GetState(out int state) == 0 && state == AudioSessionStateActive &&

                                            session.GetProcessId(out uint pid) == 0 && pid != 0)

                                        {

                                            pids.Add((int)pid);

                                        }

                                    }

                                    finally

                                    {

                                        Marshal.ReleaseComObject(session);

                                    }

                                }

                            }

                            finally

                            {

                                Marshal.ReleaseComObject(sessions);

                            }

                        }

                        finally

                        {

                            Marshal.ReleaseComObject(manager);

                        }

                    }

                    finally

                    {

                        Marshal.ReleaseComObject(device);

                    }

                }

            }

            finally

            {

                Marshal.ReleaseComObject(devices);

            }

        }

        catch (Exception)

        {

            // No audio service / no devices: no evidence.

        }

        finally

        {

            if (enumerator != null) Marshal.ReleaseComObject(enumerator);

        }

        return pids;

    }

    // ---------------- microphone in use (privacy store) ----------------

    private const string MicrophoneStore =

        @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";

    // True when Windows reports the microphone is in use right now by one of the

    // given executables (LastUsedTimeStop == 0). Reads timestamps only.

    public static bool MicrophoneInUseBy(IReadOnlyCollection<string> exeNames)

    {

        try

        {

            using var root = Registry.CurrentUser.OpenSubKey(MicrophoneStore);

            if (root == null) return false;

            var stems = exeNames

                .Select(n => Path.GetFileNameWithoutExtension(n).Replace("-", string.Empty))

                .Where(s => s.Length >= 3)

                .ToList();

            bool Matches(string keyName) => stems.Any(s => keyName.Replace("-", string.Empty).Contains(s, StringComparison.OrdinalIgnoreCase));

            foreach (var name in root.GetSubKeyNames())

            {

                if (name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))

                {

                    using var nonPackaged = root.OpenSubKey(name);

                    foreach (var app in nonPackaged?.GetSubKeyNames() ?? Array.Empty<string>())

                    {

                        // Key names are paths with '#' instead of '\': match the exe name only.

                        var exe = app[(app.LastIndexOf('#') + 1)..];

                        if (exeNames.Contains(exe, StringComparer.OrdinalIgnoreCase))

                        {

                            using var key = nonPackaged!.OpenSubKey(app);

                            if (InUse(key)) return true;

                        }

                    }

                }

                else if (Matches(name))

                {

                    using var key = root.OpenSubKey(name);

                    if (InUse(key)) return true;

                }

            }

        }

        catch (Exception)

        {

            // Store missing or not readable: no evidence.

        }

        return false;

    }

    private static bool InUse(RegistryKey? key)

    {

        if (key == null) return false;

        long start = Convert.ToInt64(key.GetValue("LastUsedTimeStart") ?? 0L);

        long stop = Convert.ToInt64(key.GetValue("LastUsedTimeStop") ?? 0L);

        return start > 0 && stop == 0;

    }

}

