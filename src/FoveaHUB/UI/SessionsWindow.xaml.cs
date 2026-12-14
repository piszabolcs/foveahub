using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FoveaHub.Infrastructure;
using FoveaHub.Logging;
using FoveaHub.Settings;

namespace FoveaHub.UI;

public partial class SessionsWindow : Window
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private CancellationTokenSource? _loadCts;

    public sealed record Item(SessionSummary S, string JsonPath)
    {
        public string Game => S.Game;
        public string StartText => S.Start.ToString("MM.dd. HH:mm", Inv);
        public string DurationText => Dur(S.DurationSeconds);
        public string AvgText => S.AvgFps is { } a ? a.ToString("0", Inv) : "--";
        public string LowText => S.Low1Fps is { } l ? l.ToString("0", Inv) : "--";
    }

    public SessionsWindow()
    {
        InitializeComponent();
        Reload();
    }

    public void Reload()
    {
        var items = new List<Item>();
        if (Directory.Exists(AppPaths.SessionsDir))
        {
            foreach (var f in Directory.EnumerateFiles(AppPaths.SessionsDir, "*.json"))
            {
                try
                {
                    if (JsonSerializer.Deserialize<SessionSummary>(File.ReadAllText(f), SettingsStore.Json) is { } s)
                        items.Add(new Item(s, f));
                }
                catch (Exception ex) { Log.Error($"Bad session summary {f}", ex); }
            }
        }
        SessionList.ItemsSource = items.OrderByDescending(i => i.S.Start).ToList();
        if (SessionList.Items.Count > 0 && SessionList.SelectedItem is null) SessionList.SelectedIndex = 0;
    }

    private async void SessionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SessionList.SelectedItem is not Item item) return;
        var s = item.S;
        TitleText.Text = $"{s.Game}  ·  {s.Start:yyyy.MM.dd. HH:mm}  ·  {Dur(s.DurationSeconds)}";

        StatsPanel.Children.Clear();
        AddStat(Loc.T("ses.st.avg"), s.AvgFps, "0");
        AddStat(Loc.T("ses.st.low1"), s.Low1Fps, "0");
        AddStat(Loc.T("ses.st.low01"), s.Low01Fps, "0");
        AddStat(Loc.T("ses.st.p99"), s.P99FrametimeMs, "0.0", " ms");
        AddStat(Loc.T("ses.st.maxft"), s.MaxFrametimeMs, "0", " ms");
        AddStat(Loc.T("ses.st.gpuavg"), s.AvgGpuLoad, "0", "%");
        AddStat(Loc.T("ses.st.gpumax"), s.MaxGpuTemp, "0", "°C");
        AddStat(Loc.T("ses.st.cpuavg"), s.AvgCpuLoad, "0", "%");
        AddStat(Loc.T("ses.st.cpumax"), s.MaxCpuTemp, "0", "°C");

        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        FpsChart.SetData([], "FPS");
        FrameChart.SetData([], "ms");
        FrameHint.Text = Loc.T("ses.loading");

        var dir = Path.GetDirectoryName(item.JsonPath)!;
        try
        {
            var (fps, frames) = await Task.Run(() => Load(dir, s, cts.Token), cts.Token);
            if (cts.IsCancellationRequested) return;
            FpsChart.SetData(fps, "FPS");
            // cap the frametime axis so one huge hitch (e.g. alt-tab) does not flatten everything else
            double cap = s.P99FrametimeMs is { } p ? Math.Max(p * 4, 50) : 100;
            FrameChart.SetData(frames, "ms", fixedMax: cap);
            FrameHint.Text = s.FramesFile is null ? Loc.T("ses.noframes") : Loc.F("ses.frames.n", frames.Length);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            FrameHint.Text = Loc.T("ses.loadfail");
            Log.Error("Session load failed", ex);
        }
    }

    private static ((double, double)[] fps, (double, double)[] frames) Load(string dir, SessionSummary s, CancellationToken ct)
    {
        var fps = new List<(double, double)>();
        var csv = Path.Combine(dir, s.CsvFile);
        if (File.Exists(csv))
        {
            foreach (var line in File.ReadLines(csv).Skip(1))
            {
                ct.ThrowIfCancellationRequested();
                var p = line.Split(',');
                if (p.Length > 2 && double.TryParse(p[0], NumberStyles.Float, Inv, out var t) &&
                    double.TryParse(p[2], NumberStyles.Float, Inv, out var f))
                    fps.Add((t, f));
            }
        }

        var frames = new List<(double, double)>();
        if (s.FramesFile is { } ff && File.Exists(Path.Combine(dir, ff)))
        {
            foreach (var line in File.ReadLines(Path.Combine(dir, ff)).Skip(1))
            {
                ct.ThrowIfCancellationRequested();
                var i = line.IndexOf(',');
                if (i > 0 && double.TryParse(line.AsSpan(0, i), NumberStyles.Float, Inv, out var t) &&
                    double.TryParse(line.AsSpan(i + 1), NumberStyles.Float, Inv, out var ms))
                    frames.Add((t, ms));
            }
        }
        return (fps.ToArray(), frames.ToArray());
    }

    private void AddStat(string label, double? value, string fmt, string unit = "")
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 22, 8) };
        panel.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("Muted"), FontSize = 12 });
        panel.Children.Add(new TextBlock
        {
            Text = value is { } v ? v.ToString(fmt, Inv) + unit : "--",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextMain"),
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
        });
        StatsPanel.Children.Add(panel);
    }

    private static string Dur(double seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) => SettingsWindow.OpenFolder(AppPaths.SessionsDir);

    private void Refresh_Click(object sender, RoutedEventArgs e) => Reload();

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var items = SessionList.SelectedItems.Cast<Item>().ToList();
        if (items.Count == 0) return;
        if (MessageBox.Show(this, Loc.F("ses.delete.ask", items.Count), Loc.T("ses.delete.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        foreach (var it in items)
        {
            var dir = Path.GetDirectoryName(it.JsonPath)!;
            foreach (var f in new[] { it.JsonPath, Path.Combine(dir, it.S.CsvFile), it.S.FramesFile is null ? null : Path.Combine(dir, it.S.FramesFile) })
                if (f is not null) try { File.Delete(f); } catch { /* ignore */ }
        }
        SessionList.SelectedItem = null;
        Reload();
    }
}
