using System.Diagnostics;

namespace EMS.ActivityAgent;

// Runs ONLY while the server says monitoring is on (valid attendance). Start() is

// called after a successful attendance check, Stop() at checkout / shift end /

// network loss, so nothing is collected before check-in or after checkout.

public sealed class SignalCollector : IDisposable

{

    private readonly object _gate = new();

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private readonly FileEventDebouncer _debouncer = new();

    private readonly List<FileSystemWatcher> _watchers = new();

    private AgentRemoteConfig? _config;

    private SignalAccumulator? _accumulator;

    private CancellationTokenSource? _loopCts;

    private Task? _loop;

    private HashSet<int>? _previousPids;

    public bool IsRunning { get; private set; }

    public string? ConfigVersion => _config?.ConfigVersion;

    public int? IdleThresholdSeconds => IsRunning ? _config?.IdleThresholdSeconds : null;

    public IReadOnlyList<string> WatchedFolders

    {

        get { lock (_gate) return _watchers.Select(w => w.Path).ToList(); }

    }

    private long NowMs => _clock.ElapsedMilliseconds;

    public void Start(AgentRemoteConfig config)

    {

        lock (_gate)

        {

            StopLocked();

            _config = config;

            _accumulator = new SignalAccumulator(NowMs);

            _previousPids = null;

            StartWatchersLocked(config);

            _loopCts = new CancellationTokenSource();

            var token = _loopCts.Token;

            _loop = Task.Run(() => SampleLoopAsync(token));

            IsRunning = true;

        }

    }

    // New configuration while running (allowlist / folders changed on the server).

    public void Apply(AgentRemoteConfig config)

    {

        lock (_gate)

        {

            if (!IsRunning)

            {

                _config = config;

                return;

            }

            bool foldersChanged = !(_config?.WorkFolders ?? new()).SequenceEqual(config.WorkFolders, StringComparer.OrdinalIgnoreCase);

            _config = config;

            if (foldersChanged)

            {

                DisposeWatchersLocked();

                StartWatchersLocked(config);

            }

        }

    }

    public void Stop()

    {

        lock (_gate)

        {

            StopLocked();

        }

    }

    // Signals since the previous snapshot; null when not running.

    public SignalsPayload? TakeSnapshot()

    {

        lock (_gate)

        {

            if (!IsRunning || _accumulator == null || _config == null)

            {

                return null;

            }

            var freshness = _config.Applications

                .GroupBy(a => a.AppKey, StringComparer.OrdinalIgnoreCase)

                .ToDictionary(g => g.Key, g => g.First().SignalFreshnessSeconds, StringComparer.OrdinalIgnoreCase);

            return _accumulator.TakeSnapshot(NowMs, freshness, _config.ConfigVersion);

        }

    }

    // One sample: foreground app, new build processes, meeting audio/microphone.

    public void SampleOnce(int sampleSeconds)

    {

        AgentRemoteConfig? config;

        SignalAccumulator? accumulator;

        lock (_gate)

        {

            config = _config;

            accumulator = _accumulator;

        }

        if (config == null || accumulator == null)

        {

            return;

        }

        var processes = WindowsSignals.ProcessTable();

        var foreground = SignalLogic.MatchForeground(WindowsSignals.ForegroundProcessId(), processes, config.Applications);

        int builds = SignalLogic.CountNewBuildProcesses(_previousPids, processes, config.BuildProcessNames);

        _previousPids = processes.Select(p => p.Pid).ToHashSet();

        bool mic = false;

        bool audio = false;

        var meetingApps = config.Applications.Where(a => a.DetectionMethod == "AudioSession").ToList();

        if (meetingApps.Count > 0)

        {

            var byPid = processes.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());

            var exeNames = meetingApps.SelectMany(a => a.ProcessNames).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            mic = WindowsSignals.ActiveAudioSessionPids(capture: true).Any(pid => SignalLogic.BelongsTo(pid, byPid, exeNames)) ||

                  WindowsSignals.MicrophoneInUseBy(exeNames);

            audio = WindowsSignals.ActiveAudioSessionPids(capture: false).Any(pid => SignalLogic.BelongsTo(pid, byPid, exeNames));

        }

        accumulator.AddSample(NowMs, sampleSeconds, foreground, mic, audio, builds);

    }

    private async Task SampleLoopAsync(CancellationToken token)

    {

        while (!token.IsCancellationRequested)

        {

            int seconds = Math.Clamp(_config?.SampleSeconds ?? 2, 1, 30);

            try

            {

                SampleOnce(seconds);

            }

            catch (Exception ex)

            {

                AgentEnvironment.Log("WARN", $"Signal sample failed: {ex.GetType().Name}: {ex.Message}");

            }

            try

            {

                await Task.Delay(TimeSpan.FromSeconds(seconds), token);

            }

            catch (OperationCanceledException)

            {

                break;

            }

        }

    }

    private void StartWatchersLocked(AgentRemoteConfig config)

    {

        foreach (var configured in config.WorkFolders.Distinct(StringComparer.OrdinalIgnoreCase).Take(10))

        {

            var folder = SignalLogic.ResolveFolder(configured, Environment.ExpandEnvironmentVariables, Directory.Exists);

            if (folder == null)

            {

                continue;

            }

            try

            {

                var watcher = new FileSystemWatcher(folder)

                {

                    IncludeSubdirectories = true,

                    InternalBufferSize = 64 * 1024,

                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size

                };

                var root = folder;

                FileSystemEventHandler onChange = (_, e) => OnFileEvent(e.FullPath, root);

                watcher.Created += onChange;

                watcher.Changed += onChange;

                watcher.Renamed += (_, e) => OnFileEvent(e.FullPath, root);

                watcher.Error += (_, _) => AgentEnvironment.Log("WARN", "A work-folder watcher overflowed; events were dropped.");

                watcher.EnableRaisingEvents = true;

                _watchers.Add(watcher);

            }

            catch (Exception ex)

            {

                AgentEnvironment.Log("WARN", $"Work folder could not be watched ({ex.GetType().Name}).");

            }

        }

    }

    private void OnFileEvent(string fullPath, string root)

    {

        if (!SignalLogic.IsCountedFileChange(fullPath, root))

        {

            return;

        }

        // Windows also reports the parent folder as "changed" when files inside it are

        // created; folder notifications are not edits.

        try

        {

            if (Directory.Exists(fullPath)) return;

        }

        catch

        {

            return;

        }

        lock (_gate)

        {

            if (!IsRunning || _accumulator == null) return;

            long now = NowMs;

            if (_debouncer.ShouldCount(fullPath, now))

            {

                _accumulator.AddFileEvent(now);

            }

        }

    }

    private void StopLocked()

    {

        IsRunning = false;

        _loopCts?.Cancel();

        _loopCts?.Dispose();

        _loopCts = null;

        _loop = null;

        DisposeWatchersLocked();

        _accumulator = null;

        _previousPids = null;

    }

    private void DisposeWatchersLocked()

    {

        foreach (var w in _watchers)

        {

            try

            {

                w.EnableRaisingEvents = false;

                w.Dispose();

            }

            catch

            {

                // Ignore.

            }

        }

        _watchers.Clear();

    }

    public void Dispose() => Stop();

}

