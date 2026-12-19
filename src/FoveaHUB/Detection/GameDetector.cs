using FoveaHub.Settings;

namespace FoveaHub.Detection;

/// <summary>Idle and Active come from the game detector; Ai is set by the controller while a local model runs and no game does.</summary>
public enum OverlayState { Idle, Active, Ai }

/// <summary>
/// Idle/Active state machine.
/// Active: a candidate keeps FPS above fpsThreshold for detectSeconds while the average GPU load is above
/// gpuLoadThreshold or the process holds GameVramMb of its own video memory (whitelisted: 2 s, no GPU condition). Among several, the one with the largest own GPU
/// busy share wins (falls back to highest FPS) so a 60 FPS chat app cannot steal the overlay from the game.
/// Idle: the game exits, or stays below the FPS threshold / silent for exitDelaySeconds.
/// </summary>
public sealed class GameDetector
{
    private const double WhitelistSeconds = 2;
    /// <summary>A process holding this much of its own video memory is a game even when the GPU is not busy (light or capped games).</summary>
    public const double GameVramMb = 1536;

    private sealed class Track
    {
        public double Since;
        public double GpuSum;
        public int GpuCount;
    }

    private readonly Dictionary<int, Track> _tracks = [];
    private DetectionSettings _settings;
    private HashSet<string> _white = [], _black = [];
    private double? _lowSince;

    public OverlayState State { get; private set; } = OverlayState.Idle;
    public int? GamePid { get; private set; }
    public string? GameName { get; private set; }
    public double ActiveSince { get; private set; }

    /// <summary>Raised on every Idle/Active change (for the log and the session recorder).</summary>
    public event Action<OverlayState, int?, string?>? StateChanged;

    public GameDetector(DetectionSettings settings) => _settings = Apply(settings);

    public void UpdateSettings(DetectionSettings settings) => _settings = Apply(settings);

    private DetectionSettings Apply(DetectionSettings s)
    {
        _white = new HashSet<string>(s.Whitelist.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        _black = new HashSet<string>(FieldCatalog.BuiltInBlacklist.Concat(s.Blacklist).Select(Normalize), StringComparer.OrdinalIgnoreCase);
        return s;
    }

    public static string Normalize(string name)
    {
        name = name.Trim();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : name + ".exe";
    }

    public bool IsBlacklisted(string name) => _black.Contains(Normalize(name));
    public bool IsWhitelisted(string name) => _white.Contains(Normalize(name));

    /// <param name="now">Seconds, monotonic.</param>
    /// <param name="candidates">Processes that presented recently, from the aggregator.</param>
    /// <param name="gpuLoadPct">Total GPU load from the sensors, null if unknown.</param>
    /// <param name="processAlive">Whether a pid still exists.</param>
    /// <param name="whitelistedRunning">Only used when FPS data is unavailable (no permission): running whitelisted processes.</param>
    /// <param name="vramMbOf">Dedicated video memory of a pid in MB (Windows GPU counters), null if unknown.</param>
    public void Tick(double now, IReadOnlyList<Candidate> candidates, double? gpuLoadPct, Func<int, bool> processAlive,
        IReadOnlyList<(int Pid, string Name)>? whitelistedRunning = null, Func<int, double?>? vramMbOf = null)
    {
        if (State == OverlayState.Active)
        {
            TickActive(now, candidates, processAlive, whitelistedRunning);
            if (State == OverlayState.Active) return;
        }
        TickIdle(now, candidates, gpuLoadPct, processAlive, whitelistedRunning, vramMbOf);
    }

    private void TickActive(double now, IReadOnlyList<Candidate> candidates, Func<int, bool> processAlive,
        IReadOnlyList<(int Pid, string Name)>? whitelistedRunning)
    {
        var pid = GamePid!.Value;
        if (!processAlive(pid))
        {
            GoIdle("process exited");
            return;
        }

        // FPS-less (no permission) whitelist mode: active while the process runs.
        if (whitelistedRunning is not null && whitelistedRunning.Any(w => w.Pid == pid)) return;

        var c = candidates.FirstOrDefault(x => x.ProcessId == pid);
        bool low = c.ProcessName is null || c.Fps < _settings.FpsThreshold;
        if (!low) { _lowSince = null; return; }

        _lowSince ??= now;
        if (now - _lowSince.Value >= _settings.ExitDelaySeconds) GoIdle("low FPS / no frames");
    }

    private void TickIdle(double now, IReadOnlyList<Candidate> candidates, double? gpuLoadPct, Func<int, bool> processAlive,
        IReadOnlyList<(int Pid, string Name)>? whitelistedRunning, Func<int, double?>? vramMbOf)
    {
        var seen = new HashSet<int>();
        var qualified = new List<Candidate>();

        foreach (var c in candidates)
        {
            if (IsBlacklisted(c.ProcessName) || c.ProcessId == Environment.ProcessId) continue;
            if (c.Fps <= _settings.FpsThreshold) continue;
            seen.Add(c.ProcessId);

            if (!_tracks.TryGetValue(c.ProcessId, out var t))
                _tracks[c.ProcessId] = t = new Track { Since = now };
            if (gpuLoadPct is { } g) { t.GpuSum += g; t.GpuCount++; }

            var elapsed = now - t.Since;
            bool ok = IsWhitelisted(c.ProcessName)
                ? elapsed >= WhitelistSeconds
                : elapsed >= _settings.DetectSeconds &&
                  (t.GpuCount == 0 || t.GpuSum / t.GpuCount > _settings.GpuLoadThreshold || vramMbOf?.Invoke(c.ProcessId) >= GameVramMb);
            if (ok) qualified.Add(c);
        }

        foreach (var pid in _tracks.Keys.Where(k => !seen.Contains(k)).ToList()) _tracks.Remove(pid);

        if (qualified.Count > 0)
        {
            var best = qualified.All(q => q.GpuBusyPct is not null)
                ? qualified.MaxBy(q => q.GpuBusyPct!.Value)
                : qualified.MaxBy(q => q.Fps);
            GoActive(now, best.ProcessId, best.ProcessName);
            return;
        }

        // The whitelist scan is refreshed every 2 s, so it may still list a process that just exited.
        if (whitelistedRunning?.FirstOrDefault(w => processAlive(w.Pid)) is { Name: not null } alive)
            GoActive(now, alive.Pid, alive.Name);
    }

    private void GoActive(double now, int pid, string name)
    {
        State = OverlayState.Active;
        GamePid = pid;
        GameName = name;
        ActiveSince = now;
        _lowSince = null;
        _tracks.Clear();
        StateChanged?.Invoke(State, pid, name);
    }

    private void GoIdle(string reason)
    {
        var (pid, name) = (GamePid, GameName);
        State = OverlayState.Idle;
        GamePid = null;
        GameName = null;
        _lowSince = null;
        _tracks.Clear();
        StateChanged?.Invoke(State, pid, $"{name} ({reason})");
    }
}
