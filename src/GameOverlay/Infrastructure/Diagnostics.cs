using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using GameOverlay.Collection;

namespace GameOverlay.Infrastructure;

/// <summary>
/// --diag &lt;file&gt; [seconds]: writes the sensor list and per-process frame statistics to a file, then exits.
/// Used to verify the data layer on a real machine without the UI.
/// </summary>
public static class Diagnostics
{
    public static void Run(string outFile, int seconds)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"GameOverlay {AppPaths.Version} diag {DateTime.Now:yyyy-MM-dd HH:mm:ss}  elevated={Elevation.IsElevated}");

        using var hw = new HardwareSource();
        sb.AppendLine("== Sensors ==");
        sb.AppendLine(hw.Dump());

        var counts = new ConcurrentDictionary<string, (int n, double sumMs, double gpuMs)>();
        using var pm = new PresentMonSource(AppPaths.PresentMonExe);
        pm.FrameReceived += s => counts.AddOrUpdate($"{s.ProcessName} ({s.ProcessId})",
            _ => (1, s.MsBetweenPresents, s.MsGpuBusy ?? 0),
            (_, c) => (c.n + 1, c.sumMs + s.MsBetweenPresents, c.gpuMs + (s.MsGpuBusy ?? 0)));
        pm.Start();
        hw.Start();
        var sw = Stopwatch.StartNew();
        Thread.Sleep(seconds * 1000);

        sb.AppendLine($"== Frames in {seconds}s, PresentMon status {pm.Status} ==");
        foreach (var kv in counts.OrderByDescending(k => k.Value.n))
        {
            var (n, sum, gpu) = kv.Value;
            sb.AppendLine($"   {kv.Key,-40} frames={n,6}  fps={n / (sum / 1000):0.0}  gpuBusy={gpu / sw.Elapsed.TotalMilliseconds * 100:0.0}%");
        }

        var s = hw.Latest;
        sb.AppendLine("== Snapshot ==");
        foreach (var p in typeof(SensorSnapshot).GetProperties())
            sb.AppendLine($"   {p.Name,-20} {p.GetValue(s) ?? "null"}");

        File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
    }
}
