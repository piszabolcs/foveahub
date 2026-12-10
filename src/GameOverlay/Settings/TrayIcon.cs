using System.Windows.Controls;
using System.Windows.Media.Imaging;
using GameOverlay.Detection;
using H.NotifyIcon;
using H.NotifyIcon.Core;

namespace GameOverlay.Settings;

/// <summary>Notification-area icon (next to the clock): grey when idle, green while a game is detected.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly AppController _app;
    private readonly TaskbarIcon _icon;
    private readonly BitmapImage _idleIcon = Load("idle.ico");
    private readonly BitmapImage _activeIcon = Load("active.ico");
    private readonly MenuItem _toggleItem;
    private OverlayState? _shownState;
    private string _lastTip = "";

    public TrayIcon(AppController app)
    {
        _app = app;
        _toggleItem = new MenuItem { Header = "Overlay elrejtése" };
        _toggleItem.Click += (_, _) => _app.ToggleOverlay();

        var settings = new MenuItem { Header = "Beállítások", FontWeight = System.Windows.FontWeights.SemiBold };
        settings.Click += (_, _) => _app.ShowSettings();
        var sessions = new MenuItem { Header = "Munkamenetek" };
        sessions.Click += (_, _) => _app.ShowSessions();
        var exit = new MenuItem { Header = "Kilépés" };
        exit.Click += (_, _) => _app.Exit();

        var menu = new ContextMenu();
        menu.Items.Add(settings);
        menu.Items.Add(sessions);
        menu.Items.Add(_toggleItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exit);

        _icon = new TaskbarIcon
        {
            IconSource = _idleIcon,
            ToolTipText = "GameOverlay",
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

        _toggleItem.Header = _app.OverlayHidden ? "Overlay megjelenítése" : "Overlay elrejtése";

        string tip;
        if (d.State == OverlayState.Active)
        {
            var fps = _app.LastModel?.Values.GetValueOrDefault(F.Fps);
            tip = $"GameOverlay – {OverlayModelBuilder.StripExe(d.GameName ?? "?")}" + (fps is null ? "" : $" ({fps} FPS)");
        }
        else tip = "GameOverlay – nincs játék";
        if (_app.OverlayHidden) tip += " – elrejtve";
        if (tip != _lastTip)
        {
            _lastTip = tip;
            _icon.ToolTipText = tip;
        }
    }

    public void ShowFirstRunHint(string hotkey) =>
        _icon.ShowNotification("A GameOverlay fut a háttérben",
            $"Ha játék indul, magától megjelenik. Be/ki: {hotkey}. Az ikont a ^ menüből az óra mellé húzhatod.",
            NotificationIcon.Info);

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

    public void Dispose() => _icon.Dispose();
}
