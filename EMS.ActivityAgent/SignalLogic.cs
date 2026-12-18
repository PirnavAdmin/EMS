using System.Text.Json.Serialization;

namespace EMS.ActivityAgent;

// =====================================================================

// MULTI-SIGNAL DETECTION - pure logic (no Windows calls; unit-tested).

// Collects METADATA ONLY:

//   * which allowlisted app (by appKey) was in the foreground, and for how long

//   * how many files changed in approved work folders (a count - no names/paths)

//   * how many build/debug tool processes started (a count)

//   * whether an allowlisted communication app had an active microphone /

//     audio session (seconds - no audio is ever read)

// Never: keystrokes, window titles, file names or contents, screenshots,

// messages or audio.

// =====================================================================

public sealed class AgentAppConfig

{

    public string AppKey { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public List<string> ProcessNames { get; set; } = new();

    public List<string> HostProcessNames { get; set; } = new();

    public string Category { get; set; } = "Development";

    public string DetectionMethod { get; set; } = "ForegroundWindow";

    public int SignalFreshnessSeconds { get; set; } = 300;

}

// Shape of GET api/Monitoring/device/config.

public sealed class AgentRemoteConfig

{

    public string? ConfigVersion { get; set; }

    public List<AgentAppConfig> Applications { get; set; } = new();

    public List<string> WorkFolders { get; set; } = new();

    public List<string> BuildProcessNames { get; set; } = new();

    public int SampleSeconds { get; set; } = 2;

    // Company idle threshold (server decides; the agent's Active/Idle label follows it).

    public int? IdleThresholdSeconds { get; set; }

}

public readonly record struct ProcessEntry(int Pid, int ParentPid, string ExeName);

public sealed class AppSignal

{

    public string AppKey { get; set; } = string.Empty;

    public int ForegroundSeconds { get; set; }

    public int LastSeenAgeSeconds { get; set; }

}

// Sent with each heartbeat (DeviceHeartbeatDto.Signals).

public sealed class SignalsPayload

{

    public int IntervalSeconds { get; set; }

    public int SampledSeconds { get; set; }

    public List<AppSignal> Apps { get; set; } = new();

    public int FileEvents { get; set; }

    public int? LastFileEventAgeSeconds { get; set; }

    public int BuildStarts { get; set; }

    public int? LastBuildAgeSeconds { get; set; }

    public int MeetingMicSeconds { get; set; }

    public int MeetingAudioSeconds { get; set; }

    public int? LastMeetingAgeSeconds { get; set; }

    [JsonPropertyName("configVersion")]

    public string? ConfigVersion { get; set; }

}

public static class SignalLogic

{

    // Whole seconds since the last keyboard/mouse input, from GetLastInputInfo's tick and the

    // current tick (both GetTickCount milliseconds since boot, no time zone involved). Unsigned

    // arithmetic keeps the result right across the 49.7-day tick wrap-around. A last-input

    // tick that is ahead of the current tick (input between the two reads) means "just now".

    public static int IdleSecondsFromTicks(uint currentTick, uint lastInputTick)

    {

        uint elapsed = unchecked(currentTick - lastInputTick);

        // More than ~24.8 days "ahead" is the read race above, not real idleness.

        if (elapsed > int.MaxValue)

        {

            return 0;

        }

        return (int)(elapsed / 1000);

    }

    private static readonly HashSet<string> ExcludedFolders = new(StringComparer.OrdinalIgnoreCase)

    {

        ".git", ".svn", ".hg", ".vs", ".idea", ".vscode", "node_modules", "bin", "obj", "dist", "build", "out",

        "target", "packages", "TestResults", "__pycache__", ".next", ".nuget", ".cache", ".angular", "coverage"

    };

    // Changes inside build output, VCS metadata and dependency folders are not edits.

    public static bool IsCountedFileChange(string fullPath, string rootFolder)

    {

        if (string.IsNullOrWhiteSpace(fullPath))

        {

            return false;

        }

        string relative = fullPath.Length > rootFolder.Length && fullPath.StartsWith(rootFolder, StringComparison.OrdinalIgnoreCase)

            ? fullPath[rootFolder.Length..]

            : fullPath;

        var parts = relative.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 0)

        {

            return false;

        }

        if (parts.Take(parts.Length - 1).Any(ExcludedFolders.Contains))

        {

            return false;

        }

        var name = parts[^1];

        // Editor temp/lock/swap files.

        return !(name.StartsWith("~$", StringComparison.Ordinal) ||

                 name.StartsWith(".#", StringComparison.Ordinal) ||

                 name.EndsWith("~", StringComparison.Ordinal) ||

                 name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||

                 name.EndsWith(".swp", StringComparison.OrdinalIgnoreCase) ||

                 name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase) ||

                 ExcludedFolders.Contains(name));

    }

    // Expands %USERPROFILE% etc.; only local, existing, non-root folders are watched.

    public static string? ResolveFolder(string configured, Func<string, string> expand, Func<string, bool> exists)

    {

        if (string.IsNullOrWhiteSpace(configured) || configured.StartsWith(@"\\", StringComparison.Ordinal))

        {

            return null;

        }

        var path = expand(configured.Trim()).TrimEnd('\\', '/');

        if (path.Length < 4 || path.Contains('%') || !Path.IsPathRooted(path) || path.StartsWith(@"\\", StringComparison.Ordinal))

        {

            return null;

        }

        return exists(path) ? path : null;

    }

    // Allowlisted apps matched by the foreground process. ForegroundWindow: foreground exe

    // is one of ProcessNames. ForegroundHostedProcess: foreground exe is a host and one of

    // its descendants is one of ProcessNames (e.g. claude.exe inside Windows Terminal).

    public static List<string> MatchForeground(

        int foregroundPid,

        IReadOnlyCollection<ProcessEntry> processes,

        IEnumerable<AgentAppConfig> apps)

    {

        var result = new List<string>();

        var fg = processes.FirstOrDefault(p => p.Pid == foregroundPid);

        if (foregroundPid <= 0 || string.IsNullOrEmpty(fg.ExeName))

        {

            return result;

        }

        HashSet<string>? descendants = null;

        foreach (var app in apps)

        {

            if (app.DetectionMethod == "ForegroundWindow" &&

                app.ProcessNames.Contains(fg.ExeName, StringComparer.OrdinalIgnoreCase))

            {

                result.Add(app.AppKey);

            }

            else if (app.DetectionMethod == "ForegroundHostedProcess" &&

                     app.HostProcessNames.Contains(fg.ExeName, StringComparer.OrdinalIgnoreCase))

            {

                descendants ??= DescendantExeNames(foregroundPid, processes);

                if (app.ProcessNames.Any(descendants.Contains))

                {

                    result.Add(app.AppKey);

                }

            }

        }

        return result;

    }

    public static HashSet<string> DescendantExeNames(int rootPid, IReadOnlyCollection<ProcessEntry> processes, int maxDepth = 6)

    {

        var children = processes.Where(p => p.Pid != p.ParentPid).ToLookup(p => p.ParentPid);

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var seen = new HashSet<int> { rootPid };

        var level = new List<int> { rootPid };

        for (int depth = 0; depth < maxDepth && level.Count > 0; depth++)

        {

            var next = new List<int>();

            foreach (var pid in level)

            {

                foreach (var child in children[pid])

                {

                    if (seen.Add(child.Pid))

                    {

                        names.Add(child.ExeName);

                        next.Add(child.Pid);

                    }

                }

            }

            level = next;

        }

        return names;

    }

    // Process (or one of its ancestors) is one of the app's executables; used to

    // attribute audio sessions that run in helper processes (e.g. WebView2 under Teams).

    public static bool BelongsTo(int pid, IReadOnlyDictionary<int, ProcessEntry> byPid, IReadOnlyCollection<string> exeNames, int maxDepth = 6)

    {

        var seen = new HashSet<int>();

        for (int depth = 0; depth <= maxDepth && byPid.TryGetValue(pid, out var entry) && seen.Add(pid); depth++)

        {

            if (exeNames.Contains(entry.ExeName, StringComparer.OrdinalIgnoreCase))

            {

                return true;

            }

            pid = entry.ParentPid;

        }

        return false;

    }

    // New processes since the previous sample whose exe is a build/debug tool.

    // The first sample only sets the baseline (already-running tools do not count).

    public static int CountNewBuildProcesses(

        HashSet<int>? previousPids,

        IReadOnlyCollection<ProcessEntry> current,

        IReadOnlyCollection<string> buildExeNames)

    {

        if (previousPids == null)

        {

            return 0;

        }

        return current.Count(p =>

            !previousPids.Contains(p.Pid) &&

            buildExeNames.Contains(p.ExeName, StringComparer.OrdinalIgnoreCase));

    }

}

// Same file saved repeatedly (editors write several events per save) counts once per window.

public sealed class FileEventDebouncer

{

    private readonly Dictionary<string, long> _last = new(StringComparer.OrdinalIgnoreCase);

    private readonly long _windowMs;

    public FileEventDebouncer(int windowMs = 2000) => _windowMs = windowMs;

    public bool ShouldCount(string path, long nowMs)

    {

        if (_last.TryGetValue(path, out var previous) && nowMs - previous < _windowMs)

        {

            _last[path] = nowMs;

            return false;

        }

        _last[path] = nowMs;

        if (_last.Count > 5000)

        {

            foreach (var key in _last.Where(kv => nowMs - kv.Value > _windowMs).Select(kv => kv.Key).ToList())

            {

                _last.Remove(key);

            }

        }

        return true;

    }

}

// Accumulates samples between heartbeats. Times use a monotonic clock (milliseconds),

// so the PC clock cannot shift ages. "Last seen" ages persist across intervals so the

// server can apply freshness windows; counts reset each interval.

public sealed class SignalAccumulator

{

    private readonly object _gate = new();

    private readonly Dictionary<string, int> _foregroundSeconds = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, long> _lastSeenMs = new(StringComparer.OrdinalIgnoreCase);

    private int _sampledSeconds;

    private int _fileEvents;

    private int _buildStarts;

    private int _micSeconds;

    private int _audioSeconds;

    private long? _lastFileMs;

    private long? _lastBuildMs;

    private long? _lastMeetingMs;

    private long _intervalStartMs;

    public SignalAccumulator(long nowMs) => _intervalStartMs = nowMs;

    public void AddSample(long nowMs, int sampleSeconds, IEnumerable<string> foregroundApps, bool micActive, bool audioActive, int buildStarts)

    {

        lock (_gate)

        {

            _sampledSeconds += sampleSeconds;

            foreach (var key in foregroundApps)

            {

                _foregroundSeconds[key] = _foregroundSeconds.GetValueOrDefault(key) + sampleSeconds;

                _lastSeenMs[key] = nowMs;

            }

            if (micActive) _micSeconds += sampleSeconds;

            if (audioActive) _audioSeconds += sampleSeconds;

            if (micActive || audioActive) _lastMeetingMs = nowMs;

            if (buildStarts > 0)

            {

                _buildStarts += buildStarts;

                _lastBuildMs = nowMs;

            }

        }

    }

    public void AddFileEvent(long nowMs)

    {

        lock (_gate)

        {

            _fileEvents++;

            _lastFileMs = nowMs;

        }

    }

    public SignalsPayload TakeSnapshot(long nowMs, IReadOnlyDictionary<string, int> freshnessByApp, string? configVersion)

    {

        lock (_gate)

        {

            int Age(long ms) => (int)Math.Max(0, (nowMs - ms) / 1000);

            var payload = new SignalsPayload

            {

                IntervalSeconds = (int)Math.Max(0, (nowMs - _intervalStartMs) / 1000),

                SampledSeconds = _sampledSeconds,

                FileEvents = _fileEvents,

                LastFileEventAgeSeconds = _lastFileMs.HasValue ? Age(_lastFileMs.Value) : null,

                BuildStarts = _buildStarts,

                LastBuildAgeSeconds = _lastBuildMs.HasValue ? Age(_lastBuildMs.Value) : null,

                MeetingMicSeconds = _micSeconds,

                MeetingAudioSeconds = _audioSeconds,

                LastMeetingAgeSeconds = _lastMeetingMs.HasValue ? Age(_lastMeetingMs.Value) : null,

                ConfigVersion = configVersion

            };

            // Apps seen in this interval, or still fresh from an earlier one.

            foreach (var (key, lastMs) in _lastSeenMs)

            {

                int age = Age(lastMs);

                int fresh = freshnessByApp.TryGetValue(key, out var f) ? f : 300;

                if (_foregroundSeconds.ContainsKey(key) || age <= fresh)

                {

                    payload.Apps.Add(new AppSignal

                    {

                        AppKey = key,

                        ForegroundSeconds = _foregroundSeconds.GetValueOrDefault(key),

                        LastSeenAgeSeconds = age

                    });

                }

            }

            _foregroundSeconds.Clear();

            _sampledSeconds = _fileEvents = _buildStarts = _micSeconds = _audioSeconds = 0;

            _intervalStartMs = nowMs;

            return payload;

        }

    }

}

