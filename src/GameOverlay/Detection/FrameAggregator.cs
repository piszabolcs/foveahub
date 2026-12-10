using System.Diagnostics;
using GameOverlay.Collection;

namespace GameOverlay.Detection;

/// <summary>FPS candidate as seen by the detector.</summary>
public readonly record struct Candidate(int ProcessId, string ProcessName, double Fps, double? GpuBusyPct, double SecondsSinceLastFrame);

/// <summary>Statistics of one process.</summary>
public sealed record FrameStats(
    double? Fps, double? FrametimeMs, double? Low1Fps, double? Low01Fps, double? P99FrametimeMs,
    long TotalFrames, double TotalMs, double[] RecentFrametimes);

/// <summary>
/// Rolling per-process buffer of the last 10 s of frames. Thread-safe: PresentMon's reader thread adds,
/// the UI tick reads. Timestamps are QPC ticks, the same clock as Stopwatch.
/// </summary>
public sealed class FrameAggregator
{
    public const double BufferSeconds = 10;
    private const double ShortWindowSeconds = 1;

    private readonly object _gate = new();
    private readonly Dictionary<int, ProcBuffer> _procs = [];
    private readonly Func<long> _now;
    private readonly double _ticksPerSecond;

    public FrameAggregator() : this(Stopwatch.GetTimestamp, Stopwatch.Frequency) { }

    /// <summary>For tests: injectable clock.</summary>
    public FrameAggregator(Func<long> now, double ticksPerSecond)
    {
        _now = now;
        _ticksPerSecond = ticksPerSecond;
    }

    private sealed class ProcBuffer(string name)
    {
        public readonly string Name = name;
        public readonly Queue<(long Ts, double Ms, double? GpuMs)> Frames = new();
        public long LastArrival;
        public long LastTs;
        public long TotalFrames;
        public double TotalMs;
    }

    public void Add(FrameSample s)
    {
        var arrival = _now();
        // PresentMon's QPC timestamp is accurate; fall back to arrival time if missing.
        var ts = s.TimestampQpc > 0 ? s.TimestampQpc : arrival;
        lock (_gate)
        {
            if (!_procs.TryGetValue(s.ProcessId, out var b))
                _procs[s.ProcessId] = b = new ProcBuffer(s.ProcessName);
            if (ts < b.LastTs) ts = b.LastTs; // keep the queue ordered
            b.Frames.Enqueue((ts, s.MsBetweenPresents, s.MsGpuBusy));
            b.LastTs = ts;
            b.LastArrival = arrival;
            b.TotalFrames++;
            b.TotalMs += s.MsBetweenPresents;
            var cutoff = ts - (long)(BufferSeconds * _ticksPerSecond);
            while (b.Frames.Count > 0 && b.Frames.Peek().Ts < cutoff) b.Frames.Dequeue();
        }
    }

    /// <summary>Every process that presented recently, with its 1 s FPS. Drops processes silent for 15 s.</summary>
    public List<Candidate> Candidates()
    {
        var now = _now();
        var list = new List<Candidate>();
        lock (_gate)
        {
            List<int>? dead = null;
            foreach (var (pid, b) in _procs)
            {
                var age = (now - b.LastArrival) / _ticksPerSecond;
                if (age > 15) { (dead ??= []).Add(pid); continue; }
                var (fps, gpuPct) = ShortWindow(b, age);
                list.Add(new Candidate(pid, b.Name, fps, gpuPct, age));
            }
            if (dead is not null) foreach (var pid in dead) _procs.Remove(pid);
        }
        return list;
    }

    private (double fps, double? gpuPct) ShortWindow(ProcBuffer b, double ageSeconds)
    {
        if (ageSeconds > 1.5 || b.Frames.Count == 0) return (0, null);
        var from = b.LastTs - (long)(ShortWindowSeconds * _ticksPerSecond);
        int n = 0; double sumMs = 0, gpuMs = 0; bool hasGpu = false;
        foreach (var f in b.Frames)
        {
            if (f.Ts < from) continue;
            n++; sumMs += f.Ms;
            if (f.GpuMs is { } g) { gpuMs += g; hasGpu = true; }
        }
        if (n == 0 || sumMs <= 0) return (0, null);
        return (n / (sumMs / 1000.0), hasGpu ? Math.Min(100, gpuMs / sumMs * 100) : null);
    }

    public FrameStats? Stats(int pid, double graphSeconds)
    {
        (long Ts, double Ms, double? GpuMs)[] frames;
        long lastTs, total; double totalMs, age;
        lock (_gate)
        {
            if (!_procs.TryGetValue(pid, out var b) || b.Frames.Count == 0) return null;
            frames = b.Frames.ToArray();
            lastTs = b.LastTs; total = b.TotalFrames; totalMs = b.TotalMs;
            age = (_now() - b.LastArrival) / _ticksPerSecond;
        }
        return Compute(frames.Select(f => (f.Ts, f.Ms)).ToArray(), lastTs, total, totalMs, age, graphSeconds, _ticksPerSecond);
    }

    internal static FrameStats Compute((long Ts, double Ms)[] frames, long lastTs, long total, double totalMs, double age,
        double graphSeconds, double ticksPerSecond)
    {
        double? fps = null, ft = null;
        if (age <= 1.5)
        {
            var from = lastTs - (long)(ShortWindowSeconds * ticksPerSecond);
            int n = 0; double sum = 0;
            foreach (var f in frames) if (f.Ts >= from) { n++; sum += f.Ms; }
            if (n > 0 && sum > 0) { fps = n / (sum / 1000.0); ft = sum / n; }
        }
        else
        {
            fps = 0;
        }

        var all = frames.Select(f => f.Ms).ToArray();
        Array.Sort(all); // ascending; the slow frames are at the end
        double? low1 = all.Length >= 100 ? 1000.0 / AverageOfTop(all, 0.01) : null;
        double? low01 = all.Length >= 1000 ? 1000.0 / AverageOfTop(all, 0.001) : null;
        double? p99 = all.Length >= 100 ? all[(int)Math.Ceiling(all.Length * 0.99) - 1] : null;

        var gFrom = lastTs - (long)(graphSeconds * ticksPerSecond);
        var recent = frames.Where(f => f.Ts >= gFrom).Select(f => f.Ms).ToArray();

        return new FrameStats(fps, ft, low1, low01, p99, total, totalMs, recent);
    }

    /// <summary>Average of the largest <paramref name="fraction"/> of a sorted-ascending array (at least one value).</summary>
    private static double AverageOfTop(double[] sortedAsc, double fraction)
    {
        int k = Math.Max(1, (int)Math.Round(sortedAsc.Length * fraction));
        double sum = 0;
        for (int i = sortedAsc.Length - k; i < sortedAsc.Length; i++) sum += sortedAsc[i];
        return sum / k;
    }
}
