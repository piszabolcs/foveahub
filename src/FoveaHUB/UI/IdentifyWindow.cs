using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FoveaHub.Overlay;

namespace FoveaHub.UI;

/// <summary>"Identify": a big monitor number in the middle of every monitor for 2.5 s, like Windows display settings.</summary>
internal sealed class IdentifyWindow : Window
{
    private readonly MonitorDesc _monitor;

    private IdentifyWindow(MonitorDesc monitor)
    {
        _monitor = monitor;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Left = -32000;
        Top = -32000;

        var accent = (Brush)Application.Current.FindResource("Accent");
        Content = new System.Windows.Controls.Border
        {
            Background = new SolidColorBrush(Color.FromArgb(230, 16, 18, 21)),
            BorderBrush = accent,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(36, 10, 36, 18),
            Child = new System.Windows.Controls.StackPanel
            {
                Children =
                {
                    new System.Windows.Controls.TextBlock
                    {
                        Text = monitor.Number.ToString(), FontSize = 120, FontWeight = FontWeights.SemiBold,
                        Foreground = accent, HorizontalAlignment = HorizontalAlignment.Center,
                    },
                    new System.Windows.Controls.TextBlock
                    {
                        Text = $"{monitor.FriendlyName}\n{monitor.Bounds.Width}×{monitor.Bounds.Height}{(monitor.IsPrimary ? " · " + Infrastructure.Loc.T("mon.primary.tag") : "")}",
                        FontSize = 16, Foreground = Brushes.White, TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                    },
                },
            },
        };
        ContentRendered += (_, _) => CenterOnMonitor();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(CenterOnMonitor, DispatcherPriority.Background);
    }

    private void CenterOnMonitor()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (!Win32.GetWindowRect(hwnd, out var r)) return;
        var b = _monitor.Bounds;
        Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, b.Left + (b.Width - r.Width) / 2, b.Top + (b.Height - r.Height) / 2, 0, 0,
            Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    public static List<Window> ShowAll()
    {
        var shown = new List<Window>();
        foreach (var m in Monitors.All())
        {
            var w = new IdentifyWindow(m);
            shown.Add(w);
            w.Show();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            t.Tick += (_, _) => { t.Stop(); w.Close(); };
            t.Start();
        }
        return shown;
    }
}
