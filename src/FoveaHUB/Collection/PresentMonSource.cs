using System.Diagnostics;
using System.IO;
using FoveaHub.Infrastructure;

namespace FoveaHub.Collection;

public enum FrameSourceStatus { Starting, Running, NoPermission, Failed, Stopped }

/// <summary>
/// Runs the bundled PresentMon.exe as a hidden child process and streams its CSV stdout as FrameSamples.
/// Restarts it after 3 s if it dies, at most 5 times a minute.
/// </summary>
public sealed class PresentMonSource : IDisposable
{
    // One ETW session per instance: --stop_existing_session would otherwise kill a second instance's capture.
    private static string SessionName => "FoveaHUB" + AppPaths.InstanceSuffix;
    private const int MaxRestartsPerMinute = 5;

    private readonly string _exePath;
    private readonly Queue<DateTime> _restarts = new();
    private readonly object _gate = new();
    private Process? _process;
    private volatile bool _disposed;
    private volatile bool _sawPermissionError;

    public event Action<FrameSample>? FrameReceived;
    public FrameSourceStatus Status { get; private set; } = FrameSourceStatus.Stopped;

    public PresentMonSource(string exePath) => _exePath = exePath;

    public void Start()
    {
        KillOrphans();
        EtwSessions.StopLeftovers(SessionName); // a killed PresentMon leaves its session behind
        StartProcess();
    }

    private void StartProcess()
    {
        if (_disposed) return;
        if (!File.Exists(_exePath))
        {
            Status = FrameSourceStatus.Failed;
            Log.Error($"PresentMon not found: {_exePath}");
            return;
        }

        var psi = new ProcessStartInfo(_exePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        foreach (var a in new[]
                 {
                     "--output_stdout", "--no_console_stats",
                     "--session_name", SessionName, "--stop_existing_session",
                     "--no_track_input",
                 })
            psi.ArgumentList.Add(a);

        try
        {
            Status = FrameSourceStatus.Starting;
            _sawPermissionError = false;
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.Exited += OnExited;
            p.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                if (e.Data.Contains("access denied", StringComparison.OrdinalIgnoreCase) ||
                    e.Data.Contains("Performance Log Users", StringComparison.OrdinalIgnoreCase) ||
                    e.Data.Contains("failed to start trace session", StringComparison.OrdinalIgnoreCase))
                {
                    _sawPermissionError = true;
                }
            };
            p.Start();
            ChildProcessJob.Add(p);
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { /* not critical */ }
            p.BeginErrorReadLine();
            lock (_gate) _process = p;

            var reader = new Thread(() => ReadLoop(p)) { IsBackground = true, Name = "PresentMon reader", Priority = ThreadPriority.BelowNormal };
            reader.Start();
        }
        catch (Exception ex)
        {
            Status = FrameSourceStatus.Failed;
            Log.Error("PresentMon start failed", ex);
        }
    }

    private void ReadLoop(Process p)
    {
        var parser = new PresentMonCsvParser(ProcessNames.Of);
        try
        {
            var stdout = p.StandardOutput;
            string? line;
            while ((line = stdout.ReadLine()) is not null)
            {
                var sample = parser.Parse(line);
                if (parser.HasHeader && Status == FrameSourceStatus.Starting) Status = FrameSourceStatus.Running;
                if (sample is { } s) FrameReceived?.Invoke(s);
            }
        }
        catch (Exception ex) when (!_disposed)
        {
            Log.Error("PresentMon read failed", ex);
        }
        catch
        {
            // shutting down
        }
    }

    private void OnExited(object? sender, EventArgs e)
    {
        if (_disposed) return;
        var code = (sender as Process)?.ExitCode ?? -1;

        if (_sawPermissionError)
        {
            Status = FrameSourceStatus.NoPermission;
            Log.Error($"PresentMon exited ({code}): no permission for ETW. FPS unavailable.");
            return;
        }

        var now = DateTime.UtcNow;
        while (_restarts.Count > 0 && now - _restarts.Peek() > TimeSpan.FromMinutes(1)) _restarts.Dequeue();
        if (_restarts.Count >= MaxRestartsPerMinute)
        {
            Status = FrameSourceStatus.Failed;
            Log.Error($"PresentMon exited ({code}) too often; giving up on FPS.");
            return;
        }

        _restarts.Enqueue(now);
        Status = FrameSourceStatus.Starting;
        Log.Info($"PresentMon exited ({code}); restarting in 3 s.");
        Task.Delay(3000).ContinueWith(_ => StartProcess());
    }

    /// <summary>Kills PresentMon instances left over from an earlier run of this app.</summary>
    private void KillOrphans()
    {
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(_exePath)))
        {
            try
            {
                var path = p.MainModule?.FileName;
                if (path is not null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(_exePath), StringComparison.OrdinalIgnoreCase))
                {
                    p.Kill();
                    Log.Info($"Killed orphaned PresentMon (pid {p.Id}).");
                }
            }
            catch
            {
                // Access denied for other users' processes: not ours.
            }
            finally { p.Dispose(); }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Status = FrameSourceStatus.Stopped;
        Process? p;
        lock (_gate) { p = _process; _process = null; }
        if (p is null) return;
        try { if (!p.HasExited) p.Kill(); } catch { /* already gone */ }
        EtwSessions.Stop(SessionName); // Kill does not end the ETW session; a leftover would hold a provider slot
        p.Dispose();
    }
}
