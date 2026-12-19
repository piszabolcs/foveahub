using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using FoveaHub.Collection;
using FoveaHub.Detection;
using FoveaHub.Infrastructure;
using FoveaHub.Logging;
using FoveaHub.Overlay;
using FoveaHub.Settings;
using FoveaHub.Startup;
using FoveaHub.UI;

namespace FoveaHub;

/// <summary>
/// Wires the layers together: L1 sources → L2 aggregator/detector (250 ms tick on the UI thread) → L3 overlay,
/// with L4 settings, tray and hotkey, and the session recorder.
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly SettingsStore _store = new();
    private readonly FrameAggregator _aggregator = new();
    private readonly HardwareSource _hardware = new();
    private readonly PresentMonSource _presentMon = new(AppPaths.PresentMonExe);
    private readonly SessionRecorder _recorder = new();
    private readonly AiDetector _ai = new();
    private readonly ModelServers _models = new();
    private readonly Queue<double> _loadHistory = new();
    private const int LoadHistoryLength = 240; // 60 s at 4 Hz
    private HashSet<string> _aiBlacklist = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _aiStart;
    private double? _aiEnergyStartJ;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer;

    private GameDetector _detector = null!;
    private OverlayWindow _overlay = null!;
    private HotkeyService _hotkey = null!;
    private TrayIcon _tray = null!;
    private SettingsWindow? _settingsWindow;
    private SessionsWindow? _sessionsWindow;

    private IntPtr _gameWindow;
    private double _lastWindowLookup = -10, _lastTopmost, _lastSecond, _lastWhitelistScan = -10;
    private IntPtr _lastForeground;
    private List<(int Pid, string Name)>? _whitelistRunning;
    private Process? _gameProcess;
    private long _sessionStartFrames;
    private double _sessionStartMs;
    private DateTime _sessionStart;
    private bool _sessionBaselineSet;

    public AppSettings Settings => _store.Current;
    public FrameAggregator Aggregator => _aggregator;
    public GameDetector Detector => _detector;
    public SensorSnapshot Sensors => _hardware.Latest;
    public FrameSourceStatus FrameStatus => _presentMon.Status;
    public string? HotkeyError { get; private set; }
    public OverlayModel? LastModel { get; private set; }
    /// <summary>Game, AI or idle, as the overlay shows it.</summary>
    public OverlayState OverlayState { get; private set; }
    public AiDetector Ai => _ai;
    public IReadOnlyList<LoadedModel> Models => _models.Latest;
    public IReadOnlyList<GpuInfo> Gpus => _hardware.Gpus;

    public AppController()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Tick();
    }

    public void Start()
    {
        var s = _store.Load();
        Loc.Apply(s.General.Language);
        Log.Info($"Start v{AppPaths.Version}, elevated={Elevation.IsElevated}");

        _detector = new GameDetector(s.Detection);
        _detector.StateChanged += OnStateChanged;

        _overlay = new OverlayWindow();
        _hotkey = new HotkeyService();
        _hotkey.Pressed += ToggleOverlay;
        _hotkey.ShowSettingsRequested += ShowSettings;
        HotkeyError = _hotkey.Register(s.Hotkey);
        if (HotkeyError is not null) Log.Error(HotkeyError);

        _tray = new TrayIcon(this);

        _presentMon.FrameReceived += f =>
        {
            _aggregator.Add(f);
            _recorder.OnFrame(f);
        };
        _presentMon.Start();
        _hardware.GpuSelection = s.General.GpuSelection;
        _hardware.Start();
        _models.Enabled = s.Ai.Enabled && s.Ai.QueryModelServers;
        _models.Start();
        _aiBlacklist = AiBlacklist(s);
        _ai.Changed += OnAiChanged;

        _store.Changed += OnSettingsChanged;
        SessionRecorder.Cleanup(s.Recording.RetentionDays);
        SyncStartupTask(s);

        _timer.Start();

        if (!s.General.FirstRunDone)
        {
            _tray.ShowFirstRunHint(HotkeyService.Describe(s.Hotkey));
            s.General.FirstRunDone = true;
            _store.Save(s);
        }
    }

    private void Tick()
    {
        try
        {
            var now = _clock.Elapsed.TotalSeconds;
            var s = _store.Current;
            var sensors = _hardware.Latest;
            var candidates = _aggregator.Candidates();

            // Without FPS data the detector can only rely on the whitelist (spec 6.2).
            bool noFps = _presentMon.Status is FrameSourceStatus.NoPermission or FrameSourceStatus.Failed;
            if (noFps && now - _lastWhitelistScan >= 2)
            {
                _lastWhitelistScan = now;
                _whitelistRunning = ScanWhitelist(s.Detection.Whitelist);
            }
            var vram = sensors.GpuProcesses.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.Max(p => p.DedicatedMb));
            _detector.Tick(now, candidates, sensors.GpuLoadPct, IsAlive, noFps ? _whitelistRunning : null,
                p => vram.TryGetValue(p, out var mb) ? mb : null);

            FrameStats? stats = null;
            if (_detector.State == OverlayState.Active && _detector.GamePid is { } pid)
            {
                stats = _aggregator.Stats(pid, s.Appearance.GraphSeconds);
                if (!_sessionBaselineSet && stats is not null)
                {
                    _sessionStartFrames = stats.TotalFrames;
                    _sessionStartMs = stats.TotalMs;
                    _sessionBaselineSet = true;
                }
                if (now - _lastWindowLookup >= 2 || _gameWindow == IntPtr.Zero)
                {
                    _lastWindowLookup = now;
                    _gameWindow = Win32.FindMainWindow(pid);
                }
            }
            else
            {
                _gameWindow = IntPtr.Zero;
            }

            // AI mode only while no game runs; the game's process never counts as AI work.
            bool game = _detector.State == OverlayState.Active;
            var presenting = candidates.Where(c => c.Fps > s.Detection.FpsThreshold).Select(c => c.ProcessId).ToHashSet();
            _ai.Tick(now, sensors.GpuProcesses, s.Ai, _aiBlacklist, _models.Latest.Count > 0, game ? _detector.GamePid : null, presenting);
            OverlayState = game ? OverlayState.Active : _ai.Active ? OverlayState.Ai : OverlayState.Idle;

            _loadHistory.Enqueue(sensors.GpuLoadPct ?? 0);
            while (_loadHistory.Count > LoadHistoryLength) _loadHistory.Dequeue();
            AiContext? ai = null;
            if (OverlayState == OverlayState.Ai)
            {
                double? wh = sensors.GpuEnergyJ is { } j && _aiEnergyStartJ is { } j0 && j >= j0 ? (j - j0) / 3600.0 : null;
                ai = new AiContext(_ai.ProcessName, _models.Latest, DateTime.Now - _aiStart, wh, [.. _loadHistory]);
            }

            var model = OverlayModelBuilder.Build(OverlayState, _detector.GameName, _detector.GamePid, stats,
                _sessionStartFrames, _sessionStartMs, DateTime.Now - _sessionStart, sensors, _presentMon.Status,
                s.General, DateTime.Now, ai);
            LastModel = model;
            _overlay.Update(model, s, _gameWindow);

            // Topmost: every 2 s and whenever the game comes to the foreground.
            var fg = Win32.GetForegroundWindow();
            if (now - _lastTopmost >= 2 || (fg != _lastForeground && fg == _gameWindow))
            {
                _lastTopmost = now;
                _overlay.ReassertTopmost();
            }
            _lastForeground = fg;

            if (now - _lastSecond >= 1)
            {
                _lastSecond = now;
                _recorder.OnSecond(stats, sensors);
                _tray.Refresh();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Tick failed", ex);
        }
    }

    private bool IsAlive(int pid)
    {
        try
        {
            if (_gameProcess is null || _gameProcess.Id != pid)
            {
                _gameProcess?.Dispose();
                _gameProcess = Process.GetProcessById(pid);
            }
            return !_gameProcess.HasExited;
        }
        catch
        {
            // Gone, or no access to its handle: if it is gone, GetProcessById throws ArgumentException.
            try { using var p = Process.GetProcessById(pid); return true; } catch { return false; }
        }
    }

    private static List<(int, string)> ScanWhitelist(List<string> whitelist)
    {
        var list = new List<(int, string)>();
        foreach (var name in whitelist)
        {
            var exe = GameDetector.Normalize(name);
            foreach (var p in Process.GetProcessesByName(exe[..^4]))
            {
                list.Add((p.Id, exe));
                p.Dispose();
            }
        }
        return list;
    }

    private void OnStateChanged(OverlayState state, int? pid, string? name)
    {
        Log.Info($"State {state}: {name} (pid {pid})");
        if (state == OverlayState.Active && pid is { } p && name is not null)
        {
            _sessionStart = DateTime.Now;
            _sessionBaselineSet = false;
            _gameWindow = IntPtr.Zero;
            if (_store.Current.Recording.Enabled) _recorder.Start(name, p, _store.Current.Recording);
        }
        else
        {
            _recorder.Stop();
            _sessionsWindow?.Reload();
        }
        _tray.Refresh();
    }

    private void OnAiChanged(bool active, string? process)
    {
        if (active)
        {
            _aiStart = DateTime.Now;
            _aiEnergyStartJ = _hardware.Latest.GpuEnergyJ;
            Log.Info($"AI mode on: {process}");
        }
        else Log.Info("AI mode off");
        _tray.Refresh();
    }

    /// <summary>Never AI work: the built-in and the user's game blacklist (browsers, launchers, the desktop compositor).</summary>
    private static HashSet<string> AiBlacklist(AppSettings s) =>
        new(FieldCatalog.BuiltInBlacklist.Concat(s.Detection.Blacklist), StringComparer.OrdinalIgnoreCase);

    private void OnSettingsChanged(AppSettings s)
    {
        Loc.Apply(s.General.Language);
        _hardware.GpuSelection = s.General.GpuSelection;
        _models.Enabled = s.Ai.Enabled && s.Ai.QueryModelServers;
        _aiBlacklist = AiBlacklist(s);
        _detector.UpdateSettings(s.Detection);
        HotkeyError = _hotkey.Register(s.Hotkey);
        if (!s.Recording.Enabled && _recorder.IsRecording) _recorder.Stop();
        SyncStartupTask(s);
        if (LastModel is not null) _overlay.Update(LastModel, s, _gameWindow);
    }

    private bool? _taskTriggerState;

    /// <summary>
    /// Keeps the scheduled task's logon trigger in line with "start with Windows". Needs elevation.
    /// On startup it only touches a task the installer created, so a portable/dev run never registers itself.
    /// </summary>
    private void SyncStartupTask(AppSettings s, bool userAction = false)
    {
        if (!Elevation.IsElevated || AppPaths.InstanceSuffix.Length > 0 || _taskTriggerState == s.General.StartWithWindows) return;
        var first = _taskTriggerState is null;
        _taskTriggerState = s.General.StartWithWindows;
        var want = s.General.StartWithWindows;
        Task.Run(() =>
        {
            // On startup only adjust a task that already starts this copy; never re-point the installed app's task.
            if (first && !userAction && !TaskSchedulerService.PointsToThisExe()) return;
            TaskSchedulerService.CreateOrUpdate(want);
        });
    }

    public void RecreateTask()
    {
        _taskTriggerState = null;
        SyncStartupTask(_store.Current, userAction: true);
    }

    public void SaveSettings(AppSettings s) => _store.Save(s);

    public bool OverlayHidden => _overlay.HiddenByUser;

    public void ToggleOverlay()
    {
        _overlay.HiddenByUser = !_overlay.HiddenByUser;
        _tray.Refresh();
    }

    public void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    public void ShowSessions()
    {
        if (_sessionsWindow is null)
        {
            _sessionsWindow = new SessionsWindow();
            _sessionsWindow.Closed += (_, _) => _sessionsWindow = null;
            _sessionsWindow.Show();
        }
        if (_sessionsWindow.WindowState == WindowState.Minimized) _sessionsWindow.WindowState = WindowState.Normal;
        _sessionsWindow.Activate();
    }

    public void Exit() => Application.Current.Shutdown();

    public void Dispose()
    {
        _timer.Stop();
        try { _recorder.Stop(); } catch { /* ignore */ }
        _presentMon.Dispose();
        _hardware.Dispose();
        _models.Dispose();
        _hotkey?.Dispose();
        _tray?.Dispose();
        _gameProcess?.Dispose();
        Log.Info("Exit");
    }
}
