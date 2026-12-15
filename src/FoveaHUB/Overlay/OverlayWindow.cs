using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using FoveaHub.Detection;
using FoveaHub.Settings;

namespace FoveaHub.Overlay;

/// <summary>
/// Transparent, always-on-top, click-through window that never takes focus.
/// It sits in the chosen corner of the monitor that holds the game window (primary monitor when idle).
/// </summary>
public sealed class OverlayWindow : Window
{
    private readonly OverlayView _view = new();
    private IntPtr _hwnd;
    private IntPtr _targetWindow;
    private AppSettings? _settings;
    private bool _hiddenByUser;
    private (int x, int y) _lastPos = (int.MinValue, int.MinValue);

    public OverlayWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Left = -32000;
        Top = -32000;
        Title = "FoveaHUB";
        Content = _view;
        RenderOptions.SetEdgeMode(_view, EdgeMode.Unspecified);
        TextOptions.SetTextRenderingMode(_view, TextRenderingMode.Grayscale);
        SizeChanged += (_, _) => Reposition(force: true);
        DpiChanged += (_, _) => Reposition(force: true);
    }

    public bool HiddenByUser
    {
        get => _hiddenByUser;
        set { _hiddenByUser = value; UpdateVisibility(); }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        var ex = Win32.GetWindowLong(_hwnd, Win32.GWL_EXSTYLE);
        Win32.SetWindowLong(_hwnd, Win32.GWL_EXSTYLE,
            ex | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
    }

    /// <param name="gameWindow">Main window of the game, or zero when idle.</param>
    public void Update(OverlayModel model, AppSettings settings, IntPtr gameWindow)
    {
        _settings = settings.ForState(model.State); // the AI card has its own monitor and position
        _targetWindow = gameWindow;
        _view.SetModel(model, settings);
        UpdateVisibility(model);
        Reposition(force: false);
    }

    private OverlayModel? _lastModel;

    private void UpdateVisibility(OverlayModel? model = null)
    {
        if (model is not null) _lastModel = model;
        bool show = !_hiddenByUser && !_view.IsEmpty && _lastModel is not null &&
                    (_lastModel.State != OverlayState.Idle || (_settings?.Appearance.ShowWhenIdle ?? true));
        if (show && !IsVisible) { Show(); Reposition(force: true); }
        else if (!show && IsVisible) Hide();
    }

    /// <summary>Re-asserts topmost; called every 2 s and when the game comes to the foreground.</summary>
    public void ReassertTopmost()
    {
        if (_hwnd == IntPtr.Zero || !IsVisible) return;
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    private void Reposition(bool force)
    {
        if (_hwnd == IntPtr.Zero || _settings is null || !IsVisible) return;
        var a = _settings.Appearance;
        // In AI mode _settings is the AI card's: its ActiveMonitor is "primary" or a device name (no game window to follow).
        bool active = _lastModel?.State is OverlayState.Active or OverlayState.Ai;

        // Target monitor: while a game runs, the game's monitor or a chosen one; without a game, a chosen one or the primary.
        // A chosen monitor that is no longer connected falls back to the primary.
        MonitorDesc? target;
        IntPtr gameMonitor = _targetWindow != IntPtr.Zero ? Win32.MonitorFromWindow(_targetWindow, Win32.MONITOR_DEFAULTTONEAREST) : IntPtr.Zero;
        if (active)
            target = a.ActiveMonitor == MonitorChoice.Game
                ? (gameMonitor != IntPtr.Zero ? Monitors.FromHandle(gameMonitor) : null)
                : Monitors.Find(a.ActiveMonitor);
        else
            target = a.IdleMonitor == MonitorChoice.Primary ? null : Monitors.Find(a.IdleMonitor);
        target ??= Monitors.Primary();
        if (target is null) return;

        // A borderless fullscreen game covers the taskbar: then the whole monitor is the area, otherwise the work area.
        var area = target.WorkArea;
        if (target.Handle == gameMonitor && Win32.GetWindowRect(_targetWindow, out var gr))
        {
            var m = target.Bounds;
            if (gr.Left <= m.Left && gr.Top <= m.Top && gr.Right >= m.Right && gr.Bottom >= m.Bottom) area = m;
        }

        if (!Win32.GetWindowRect(_hwnd, out var own)) return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int ox = (int)Math.Round(a.OffsetX * scale), oy = (int)Math.Round(a.OffsetY * scale);
        var (x, y) = OverlayPlacement.Compute(area.Left, area.Top, area.Width, area.Height, own.Width, own.Height, a.Corner, ox, oy);

        if (!force && (x, y) == _lastPos) return;
        _lastPos = (x, y);
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }
}