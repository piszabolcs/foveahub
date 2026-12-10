using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GameOverlay.Detection;
using GameOverlay.Settings;

namespace GameOverlay.Overlay;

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
        Title = "GameOverlay";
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
        _settings = settings;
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
                    (_lastModel.State == OverlayState.Active || (_settings?.Appearance.ShowWhenIdle ?? true));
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

        var monitor = _targetWindow != IntPtr.Zero
            ? Win32.MonitorFromWindow(_targetWindow, Win32.MONITOR_DEFAULTTONEAREST)
            : Win32.MonitorFromPoint(default, Win32.MONITOR_DEFAULTTOPRIMARY);
        var mi = Win32.MonitorInfo(monitor) ?? Win32.MonitorInfo(Win32.MonitorFromPoint(default, Win32.MONITOR_DEFAULTTOPRIMARY));
        if (mi is null) return;

        // A borderless fullscreen game covers the taskbar: then the whole monitor is the area, otherwise the work area.
        var area = mi.Value.rcWork;
        if (_targetWindow != IntPtr.Zero && Win32.GetWindowRect(_targetWindow, out var gr))
        {
            var m = mi.Value.rcMonitor;
            if (gr.Left <= m.Left && gr.Top <= m.Top && gr.Right >= m.Right && gr.Bottom >= m.Bottom) area = m;
        }

        if (!Win32.GetWindowRect(_hwnd, out var own)) return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var a = _settings.Appearance;
        int ox = (int)Math.Round(a.OffsetX * scale), oy = (int)Math.Round(a.OffsetY * scale);
        int x = a.Corner is Corner.TopLeft or Corner.BottomLeft ? area.Left + ox : area.Right - own.Width - ox;
        int y = a.Corner is Corner.TopLeft or Corner.TopRight ? area.Top + oy : area.Bottom - own.Height - oy;

        if (!force && (x, y) == _lastPos) return;
        _lastPos = (x, y);
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }
}
