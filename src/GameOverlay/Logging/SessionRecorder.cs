using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using GameOverlay.Collection;
using GameOverlay.Detection;
using GameOverlay.Infrastructure;
using GameOverlay.Settings;

namespace GameOverlay.Logging;

/// <summary>Summary of one recorded session, stored next to the CSV as &lt;base&gt;.json.</summary>
public sealed record SessionSummary
{
    public string Game { get; init; } = "";
    public DateTime Start { get; init; }
    public DateTime End { get; init; }
    public double DurationSeconds { get; init; }
    public long Frames { get; init; }
    public double? AvgFps { get; init; }
    public double? Low1Fps { get; init; }
    public double? Low01Fps { get; init; }
    public double? P99FrametimeMs { get; init; }
    public double? MaxFrametimeMs { get; init; }
    public double? AvgGpuLoad { get; init; }
    public double? MaxGpuTemp { get; init; }
    public double? AvgCpuLoad { get; init; }
    public double? MaxCpuTemp { get; init; }
    public string CsvFile { get; init; } = "";
    public string? FramesFile { get; init; }
}

/// <summary>
/// Writes a session while the state is Active:
///   &lt;base&gt;.csv         one row per second (FPS, 1% low, frametime, every sensor) – opens in Excel
///   &lt;base&gt;.frames.csv  one row per frame (time, frametime) – for the detailed graph
///   &lt;base&gt;.json        summary, written when the session ends
/// File I/O runs on its own background thread; the PresentMon thread only enqueues.
/// </summary>
public sealed class SessionRecorder : IDisposable
{
    private const int MinSessionSeconds = 15;
    private const int MaxFramesInMemory = 3_000_000;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly BlockingCollection<string?> _secondLines = new(10_000);
    private readonly ConcurrentQueue<double> _frameQueue = new();
    private Thread? _writer;
    private volatile bool _running;

    private string _base = "";
    private string _game = "";
    private int _pid;
    private DateTime _start;
    private double _elapsedMs;
    private bool _saveFrames;
    private readonly List<double> _frametimes = [];
    private readonly List<(double gpuLoad, double cpuLoad)> _loads = [];
    private double? _maxGpuTemp, _maxCpuTemp;

    public bool IsRecording => _running;
    public int Pid => _pid;

    public static void Cleanup(int retentionDays)
    {
        try
        {
            if (!Directory.Exists(AppPaths.SessionsDir)) return;
            var limit = DateTime.Now.AddDays(-retentionDays);
            foreach (var f in Directory.EnumerateFiles(AppPaths.SessionsDir))
                if (File.GetLastWriteTime(f) < limit) File.Delete(f);
        }
        catch (Exception ex) { Log.Error("Session cleanup failed", ex); }
    }

    public void Start(string game, int pid, RecordingSettings settings)
    {
        if (_running) Stop();
        Directory.CreateDirectory(AppPaths.SessionsDir);
        _game = OverlayModelBuilder.StripExe(game);
        _pid = pid;
        _start = DateTime.Now;
        _elapsedMs = 0;
        _saveFrames = settings.SaveFrames;
        _frametimes.Clear();
        _loads.Clear();
        _maxGpuTemp = _maxCpuTemp = null;
        var safe = string.Concat(_game.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        _base = Path.Combine(AppPaths.SessionsDir, $"{_start:yyyy-MM-dd_HH-mm-ss}_{safe}");
        while (_frameQueue.TryDequeue(out _)) { }

        _running = true;
        _writer = new Thread(WriterLoop) { IsBackground = true, Name = "Session writer", Priority = ThreadPriority.BelowNormal };
        _writer.Start();
    }

    /// <summary>Called from the PresentMon reader thread for every frame.</summary>
    public void OnFrame(FrameSample s)
    {
        if (_running && s.ProcessId == _pid) _frameQueue.Enqueue(s.MsBetweenPresents);
    }

    /// <summary>Called once a second from the UI tick.</summary>
    public void OnSecond(FrameStats? stats, SensorSnapshot s)
    {
        if (!_running) return;
        var t = (DateTime.Now - _start).TotalSeconds;
        if (s.GpuLoadPct is { } gl && s.CpuLoadPct is { } cl) _loads.Add((gl, cl));
        if (s.GpuTempC is { } gt) _maxGpuTemp = Math.Max(_maxGpuTemp ?? gt, gt);
        if (s.CpuTempC is { } ct) _maxCpuTemp = Math.Max(_maxCpuTemp ?? ct, ct);

        string N(double? v, string fmt = "0.0") => v is { } d ? d.ToString(fmt, Inv) : "";
        var line = string.Join(",",
            t.ToString("0.0", Inv), DateTime.Now.ToString("HH:mm:ss", Inv),
            N(stats?.Fps), N(stats?.Low1Fps), N(stats?.FrametimeMs, "0.00"), N(stats?.P99FrametimeMs, "0.00"),
            N(s.GpuLoadPct), N(s.GpuTempC), N(s.GpuClockMhz, "0"), N(s.GpuPowerW), N(s.VramUsedMb, "0"),
            N(s.CpuLoadPct), N(s.CpuTempC), N(s.CpuClockMhz, "0"), N(s.CpuPowerW), N(s.RamUsedGb, "0.00"));
        _secondLines.TryAdd(line);
    }

    private const string SecondHeader =
        "time_s,clock,fps,low1_fps,frametime_ms,p99_frametime_ms,gpu_load_pct,gpu_temp_c,gpu_clock_mhz,gpu_power_w,vram_mb,cpu_load_pct,cpu_temp_c,cpu_clock_mhz,cpu_power_w,ram_gb";

    private void WriterLoop()
    {
        StreamWriter? sec = null, frames = null;
        try
        {
            sec = new StreamWriter(_base + ".csv", false, new UTF8Encoding(false));
            sec.WriteLine(SecondHeader);
            if (_saveFrames)
            {
                frames = new StreamWriter(_base + ".frames.csv", false, new UTF8Encoding(false), 1 << 16);
                frames.WriteLine("time_s,frametime_ms");
            }

            while (true)
            {
                bool more = _secondLines.TryTake(out var line, 250);
                if (more && line is null) break; // stop marker
                if (line is not null) sec.WriteLine(line);
                DrainFrames(frames);
                if (more) sec.Flush();
                frames?.Flush();
            }
            DrainFrames(frames);
        }
        catch (Exception ex)
        {
            Log.Error("Session write failed", ex);
        }
        finally
        {
            sec?.Dispose();
            frames?.Dispose();
        }
    }

    private void DrainFrames(StreamWriter? frames)
    {
        while (_frameQueue.TryDequeue(out var ms))
        {
            _elapsedMs += ms;
            if (_frametimes.Count < MaxFramesInMemory) _frametimes.Add(ms);
            frames?.WriteLine($"{(_elapsedMs / 1000).ToString("0.0000", Inv)},{ms.ToString("0.000", Inv)}");
        }
    }

    /// <summary>Ends the session and writes the summary. Sessions shorter than 15 s are deleted.</summary>
    public SessionSummary? Stop()
    {
        if (!_running) return null;
        _running = false;
        _secondLines.Add(null);
        _writer?.Join(5000);
        _writer = null;

        var end = DateTime.Now;
        var duration = (end - _start).TotalSeconds;
        if (duration < MinSessionSeconds)
        {
            foreach (var ext in new[] { ".csv", ".frames.csv", ".json" })
                try { File.Delete(_base + ext); } catch { /* ignore */ }
            return null;
        }

        var ft = _frametimes.ToArray();
        Array.Sort(ft);
        double sum = 0; foreach (var v in ft) sum += v;
        double? Top(double fraction, int min)
        {
            if (ft.Length < min) return null;
            int k = Math.Max(1, (int)Math.Round(ft.Length * fraction));
            double s = 0; for (int i = ft.Length - k; i < ft.Length; i++) s += ft[i];
            return 1000.0 / (s / k);
        }

        var summary = new SessionSummary
        {
            Game = _game,
            Start = _start,
            End = end,
            DurationSeconds = duration,
            Frames = ft.Length,
            AvgFps = ft.Length > 0 && sum > 0 ? ft.Length / (sum / 1000) : null,
            Low1Fps = Top(0.01, 100),
            Low01Fps = Top(0.001, 1000),
            P99FrametimeMs = ft.Length >= 100 ? ft[(int)Math.Ceiling(ft.Length * 0.99) - 1] : null,
            MaxFrametimeMs = ft.Length > 0 ? ft[^1] : null,
            AvgGpuLoad = _loads.Count > 0 ? _loads.Average(l => l.gpuLoad) : null,
            AvgCpuLoad = _loads.Count > 0 ? _loads.Average(l => l.cpuLoad) : null,
            MaxGpuTemp = _maxGpuTemp,
            MaxCpuTemp = _maxCpuTemp,
            CsvFile = Path.GetFileName(_base + ".csv"),
            FramesFile = _saveFrames ? Path.GetFileName(_base + ".frames.csv") : null,
        };
        try
        {
            File.WriteAllText(_base + ".json", JsonSerializer.Serialize(summary, SettingsStore.Json));
        }
        catch (Exception ex) { Log.Error("Session summary write failed", ex); }
        _frametimes.Clear();
        return summary;
    }

    public void Dispose() => Stop();
}
