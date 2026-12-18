using System.Text.RegularExpressions;
using EmployeeManagementSystem.Models;

namespace EmployeeManagementSystem.Services
{
    // =====================================================================
    // CENTRAL ACTIVITY CLASSIFICATION
    // Every counted segment (server timestamps, inside attendance) gets exactly ONE
    // class. Priority (first match wins):
    //   1. Meeting (High)      meeting app microphone active >= MeetingMinPercent of the interval
    //   2. Active (High)       keyboard/mouse input within IdleThresholdSeconds
    //   3. Meeting (Medium)    meeting app audio active >= MeetingMinPercent AND input within
    //                          MeetingAudioInputWindowSeconds (audio alone is never enough)
    //   4. WorkActivity (High) build/debug tool started within BuildFreshnessSeconds AND input
    //                          within WorkInputWindowSeconds
    //      WorkActivity (Med.) approved-folder file change within FileFreshnessSeconds AND an
    //                          allowlisted Development/AI app seen within its freshness AND input
    //                          within WorkInputWindowSeconds
    //   5. Idle                anything else. An open app, old file changes or audio without
    //                          input are recorded as evidence only.
    // Offline is not classified here: it is attendance time with no heartbeat (reports).
    // Durations never come from the agent; the agent only supplies evidence.
    // =====================================================================

    public static class ActivityClasses
    {
        public const string Active = "Active";
        public const string WorkActivity = "WorkActivity";
        public const string Meeting = "Meeting";
        public const string Idle = "Idle";
        public const string Offline = "Offline";

        // Report order; also the priority used to resolve overlapping segments.
        public static readonly string[] Recorded = { Meeting, Active, WorkActivity, Idle };
        public static readonly string[] All = { Active, WorkActivity, Meeting, Idle, Offline };
    }

    // What the agent reports for the interval just ended (metadata only).
    public sealed class DeviceSignalsDto
    {
        public int IntervalSeconds { get; set; }
        public int SampledSeconds { get; set; }
        public List<DeviceAppSignalDto>? Apps { get; set; }
        public int FileEvents { get; set; }
        public int? LastFileEventAgeSeconds { get; set; }
        public int BuildStarts { get; set; }
        public int? LastBuildAgeSeconds { get; set; }
        public int MeetingMicSeconds { get; set; }
        public int MeetingAudioSeconds { get; set; }
        public int? LastMeetingAgeSeconds { get; set; }
        public string? ConfigVersion { get; set; }
    }

    public sealed class DeviceAppSignalDto
    {
        public string? AppKey { get; set; }
        public int ForegroundSeconds { get; set; }
        public int LastSeenAgeSeconds { get; set; }
    }

    public sealed record ClassificationResult(string Classification, string Confidence, string Reasons);

    public static class ActivityClassifier
    {
        private const int MaxAge = 7 * 24 * 3600;

        public static ClassificationResult Classify(
            int idleSeconds,
            DeviceSignalsDto? signals,
            IReadOnlyCollection<EffectiveApp> enabledApps,
            ActivityClassificationSetting s)
        {
            idleSeconds = Math.Clamp(idleSeconds, 0, MaxAge);

            // Agent without multi-signal support: keyboard/mouse only.
            if (signals == null)
            {
                return idleSeconds < s.IdleThresholdSeconds
                    ? new(ActivityClasses.Active, "High", $"input {idleSeconds}s ago; keyboard/mouse only")
                    : new(ActivityClasses.Idle, "High", $"no input for {idleSeconds}s; keyboard/mouse only");
            }

            var apps = enabledApps.ToDictionary(a => a.AppKey, StringComparer.OrdinalIgnoreCase);

            // Interval length the ratios are measured against (never trust > what was sampled).
            int interval = Math.Clamp(signals.IntervalSeconds, 0, 3600);
            int sampled = Math.Clamp(signals.SampledSeconds, 0, Math.Max(interval, 1));
            int basis = Math.Max(1, sampled);
            int mic = Math.Clamp(signals.MeetingMicSeconds, 0, basis);
            int audio = Math.Clamp(signals.MeetingAudioSeconds, 0, basis);

            // Meeting evidence only counts when this company has an enabled meeting app.
            bool meetingAppEnabled = apps.Values.Any(a => a.DetectionMethod == DetectionMethods.AudioSession);
            if (!meetingAppEnabled) { mic = 0; audio = 0; }

            int micPct = mic * 100 / basis;
            int audioPct = audio * 100 / basis;

            // Only allowlisted, enabled apps are accepted (unknown keys are ignored).
            // Negative ages are invalid data, never "fresh" evidence.
            var seen = (signals.Apps ?? new List<DeviceAppSignalDto>())
                .Where(a => !string.IsNullOrWhiteSpace(a.AppKey) && apps.ContainsKey(a.AppKey!) && a.LastSeenAgeSeconds >= 0)
                .Select(a => (App: apps[a.AppKey!], Age: Math.Clamp(a.LastSeenAgeSeconds, 0, MaxAge), Fg: Math.Clamp(a.ForegroundSeconds, 0, basis)))
                .ToList();

            var devContext = seen
                .Where(x => (x.App.Category == AppCategories.Development || x.App.Category == AppCategories.AIAssistant) &&
                            x.Age <= x.App.SignalFreshnessSeconds)
                .Select(x => x.App.AppKey)
                .ToList();

            int fileEvents = Math.Max(0, signals.FileEvents);
            int? fileAge = signals.LastFileEventAgeSeconds is int fa && fa >= 0 ? Math.Min(fa, MaxAge) : null;
            int? buildAge = signals.LastBuildAgeSeconds is int ba && ba >= 0 ? Math.Min(ba, MaxAge) : null;
            bool fileFresh = fileAge.HasValue && fileAge.Value <= s.FileFreshnessSeconds;
            bool buildFresh = buildAge.HasValue && buildAge.Value <= s.BuildFreshnessSeconds;
            bool inputForWork = idleSeconds <= s.WorkInputWindowSeconds;

            string evidence =
                $"input {idleSeconds}s ago; apps [{string.Join(",", seen.Select(x => $"{x.App.AppKey}:{x.Fg}s/{x.Age}s"))}]; " +
                $"files {fileEvents} (last {(fileAge?.ToString() ?? "-")}s); builds {Math.Max(0, signals.BuildStarts)} (last {(buildAge?.ToString() ?? "-")}s); " +
                $"meeting mic {micPct}% audio {audioPct}%";

            if (micPct >= s.MeetingMinPercent)
                return new(ActivityClasses.Meeting, "High", Trim($"Meeting: microphone in use by meeting app | {evidence}"));

            if (idleSeconds < s.IdleThresholdSeconds)
                return new(ActivityClasses.Active, "High", Trim($"Active: recent keyboard/mouse | {evidence}"));

            if (audioPct >= s.MeetingMinPercent && idleSeconds <= s.MeetingAudioInputWindowSeconds)
                return new(ActivityClasses.Meeting, "Medium", Trim($"Meeting: meeting audio with recent input | {evidence}"));

            if (inputForWork && buildFresh)
                return new(ActivityClasses.WorkActivity, "High", Trim($"WorkActivity: build/debug started | {evidence}"));

            if (inputForWork && fileFresh && devContext.Count > 0)
                return new(ActivityClasses.WorkActivity, "Medium", Trim($"WorkActivity: work-folder changes with {string.Join(",", devContext)} | {evidence}"));

            var why = new List<string>();
            if (audioPct >= s.MeetingMinPercent) why.Add("meeting audio without recent input (possible meeting, not counted)");
            if (!inputForWork && (fileFresh || buildFresh)) why.Add($"file/build evidence but no input for {idleSeconds}s");
            if (inputForWork && fileFresh && devContext.Count == 0) why.Add("file changes without an allowlisted dev app");
            if (devContext.Count > 0 && !fileFresh && !buildFresh) why.Add("app open only");
            if (why.Count == 0) why.Add("no qualifying signal");

            return new(ActivityClasses.Idle, "High", Trim($"Idle: {string.Join("; ", why)} | {evidence}"));
        }

        private static string Trim(string text) => text.Length <= 400 ? text : text[..400];

        // Seconds per class inside the windows, never overlapping: classes are taken in
        // priority order and each only gets time not already given to a higher class.
        // Sum of all classes == clipped tracked time.
        public static Dictionary<string, long> Breakdown(
            IEnumerable<(DateTime Start, DateTime End, string Class)> segments,
            IReadOnlyList<(DateTime Start, DateTime End)> windows)
        {
            var list = segments.ToList();
            var result = ActivityClasses.Recorded.ToDictionary(c => c, _ => 0L);
            var cumulative = new List<(DateTime Start, DateTime End)>();
            long previous = 0;

            foreach (var cls in ActivityClasses.Recorded)
            {
                cumulative.AddRange(list.Where(x => x.Class == cls).Select(x => (x.Start, x.End)));
                long total = AttendanceGate.ClippedSeconds(cumulative, windows);
                result[cls] = total - previous;
                previous = total;
            }

            // Unknown labels (should not happen) count as Idle.
            var unknown = list.Where(x => !ActivityClasses.Recorded.Contains(x.Class)).Select(x => (x.Start, x.End));
            cumulative.AddRange(unknown);
            long all = AttendanceGate.ClippedSeconds(cumulative, windows);
            result[ActivityClasses.Idle] += all - previous;

            return result;
        }
    }

    // Validation for company settings and approved folders.
    public static class ActivitySettingsRules
    {
        public const int MaxFolders = 10;

        private static readonly string[] BlockedRoots =
        {
            @"C:\Windows", @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData", @"C:\$Recycle.Bin", @"C:\System Volume Information"
        };

        // Normalised folder, or null when not allowed. Accepted: %USERPROFILE%\... or a local
        // drive path X:\folder (not a drive root, not a system folder, no UNC/wildcards/'..').
        public static string? NormaliseFolder(string? input)
        {
            var path = (input ?? string.Empty).Trim().Replace('/', '\\').TrimEnd('\\');

            if (path.Length < 4 || path.Length > 260 || path.IndexOfAny(new[] { '*', '?', '"', '<', '>', '|' }) >= 0)
                return null;

            if (path.Split('\\').Any(p => p == ".." || p == "."))
                return null;

            if (path.StartsWith("%USERPROFILE%", StringComparison.OrdinalIgnoreCase))
            {
                var rest = path["%USERPROFILE%".Length..];

                if (rest.Length > 0 && !rest.StartsWith('\\')) return null;
                if (rest.Contains('%')) return null;

                return "%USERPROFILE%" + rest;
            }

            if (!Regex.IsMatch(path, @"^[A-Za-z]:\\[^\\%:]") || path.Contains('%') || path.IndexOf(':', 2) >= 0)
                return null;

            if (BlockedRoots.Any(b => path.Equals(b, StringComparison.OrdinalIgnoreCase) ||
                                      path.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase)))
                return null;

            return char.ToUpperInvariant(path[0]) + path[1..];
        }

        public static string? Validate(ActivityClassificationSetting s)
        {
            if (s.IdleThresholdSeconds is < 60 or > 3600) return "idleThresholdSeconds must be between 60 and 3600.";
            if (s.WorkInputWindowSeconds is < 60 or > 7200) return "workInputWindowSeconds must be between 60 and 7200.";
            if (s.WorkInputWindowSeconds < s.IdleThresholdSeconds) return "workInputWindowSeconds cannot be shorter than idleThresholdSeconds.";
            if (s.FileFreshnessSeconds is < 30 or > 3600) return "fileFreshnessSeconds must be between 30 and 3600.";
            if (s.BuildFreshnessSeconds is < 30 or > 3600) return "buildFreshnessSeconds must be between 30 and 3600.";
            if (s.MeetingMinPercent is < 10 or > 100) return "meetingMinPercent must be between 10 and 100.";
            if (s.MeetingAudioInputWindowSeconds is < 60 or > 7200) return "meetingAudioInputWindowSeconds must be between 60 and 7200.";

            var builds = ActivityApplicationRules.ParseProcessNames(s.BuildProcessNames, 20);
            if (!string.IsNullOrWhiteSpace(s.BuildProcessNames) && builds == null)
                return "buildProcessNames must be up to 20 comma-separated executable names ending in .exe.";

            return null;
        }

        public static ActivityClassificationSetting Defaults() => new()
        {
            ScopeKey = "global",
            BuildProcessNames = "MSBuild.exe,dotnet.exe,VBCSCompiler.exe,csc.exe,cl.exe,link.exe,vsdbg.exe,VsDebugConsole.exe,msvsmon.exe,cargo.exe,rustc.exe,go.exe,javac.exe"
        };
    }
}
