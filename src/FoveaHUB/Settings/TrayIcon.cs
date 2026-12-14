using System.Windows.Controls;
using System.Windows.Media.Imaging;
using FoveaHub.Detection;
using FoveaHub.Infrastructure;
using H.NotifyIcon;
using H.NotifyIcon.Core;

namespace FoveaHub.Settings;

/// <summary>Notification-area icon (next to the clock): grey when idle, coloured while a game is detected.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly AppController _app;
    private readonly TaskbarIcon _icon;
    private readonly BitmapImage _idleIcon = Load("idle.ico");
    private readonly BitmapImage _activeIcon = Load("active.ico");
    private readonly MenuItem _toggleItem;
    private readonly MenuItem _settingsItem;
    private readonly MenuItem _sessionsItem;
    private readonly MenuItem _exitItem;
    private OverlayState? _shownState;
    private string _lastTip = "";

    public TrayIcon(AppController app)
    {
        _app = app;
        _toggleItem = new MenuItem();
        _toggleItem.Click += (_, _) => _app.ToggleOverlay();
        _settingsItem = new MenuItem { FontWeight = System.Windows.FontWeights.SemiBold };
        _settingsItem.Click += (_, _) => _app.ShowSettings();
        _sessionsItem = new MenuItem();
        _sessionsItem.Click += (_, _) => _app.ShowSessions();
        _exitItem = new MenuItem();
        _exitItem.Click += (_, _) => _app.Exit();

        var menu = new ContextMenu();
        menu.Items.Add(_settingsItem);
        menu.Items.Add(_sessionsItem);
        menu.Items.Add(_toggleItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(_exitItem);
        Loc.Changed += Refresh;

        _icon = new TaskbarIcon
        {
            IconSource = _idleIcon,
            ToolTipText = "FoveaHUB",
            ContextMenu = menu,
            MenuActivation = PopupActivationMode.RightClick,
            NoLeftClickDelay = true,
        };
        _icon.TrayLeftMouseUp += (_, _) => _app.ShowSettings();
        // Efficiency mode would throttle the whole process (EcoQoS); the overlay must keep its 4 Hz.
        _icon.ForceCreate(enablesEfficiencyMode: false);
        Refresh();
    }

    public void Refresh()
    {
        var d = _app.Detector;
        if (_shownState != d.State)
        {
            _shownState = d.State;
            _icon.IconSource = d.State == OverlayState.Active ? _activeIcon : _idleIcon;
        }

        _toggleItem.Header = Loc.T(_app.OverlayHidden ? "tray.show" : "tray.hide");
        _settingsItem.Header = Loc.T("tray.settings");
        _sessionsItem.Header = Loc.T("tray.sessions");
        _exitItem.Header = Loc.T("tray.exit");

        string tip;
        if (d.State == OverlayState.Active)
        {
            var fps = _app.LastModel?.Values.GetValueOrDefault(F.Fps);
            tip = $"FoveaHUB – {OverlayModelBuilder.StripExe(d.GameName ?? "?")}" + (fps is null ? "" : $" ({fps} FPS)");
        }
        else tip = $"FoveaHUB – {Loc.T("tray.nogame")}";
        if (_app.OverlayHidden) tip += $" – {Loc.T("tray.hidden")}";
        if (tip != _lastTip)
        {
            _lastTip = tip;
            _icon.ToolTipText = tip;
        }
    }

    public void ShowFirstRunHint(string hotkey) =>
        _icon.ShowNotification(Loc.T("tray.first.title"), Loc.F("tray.first.body", hotkey), NotificationIcon.Info);

    private static BitmapImage Load(string name)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri($"pack://application:,,,/Assets/{name}");
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public void Dispose()
    {
        Loc.Changed -= Refresh;
        _icon.Dispose();
    }
}
