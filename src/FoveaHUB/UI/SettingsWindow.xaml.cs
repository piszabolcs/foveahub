using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Threading;
using FoveaHub.Collection;
using FoveaHub.Detection;
using FoveaHub.Infrastructure;
using FoveaHub.Settings;
using FoveaHub.Startup;

namespace FoveaHub.UI;

/// <summary>
/// Settings: a sidebar with pages. Every change is saved 200 ms after the last edit and takes effect on the
/// overlay immediately. A field with an invalid value turns red and nothing is saved until it is fixed.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly AppController _app;
    private AppSettings _s;
    private ObservableCollection<GroupRow> _groups = [];
    private readonly ObservableCollection<string> _white = [];
    private readonly ObservableCollection<string> _black = [];
    private readonly ObservableCollection<string> _aiProcs = [];
    private string _gpuListKey = "";
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _liveTimer;
    private bool _loading;
    /// <summary>True while the Appearance and Fields pages edit the AI card instead of the game card.</summary>
    private bool _editAi;
    private AppearanceSettings EA => _editAi ? _s.AiAppearance! : _s.Appearance;
    private readonly Stopwatch _previewClock = Stopwatch.StartNew();
    private ScrollViewer[] _pages = [];

    public static readonly DependencyProperty GraphEnabledProperty = DependencyProperty.Register(
        nameof(GraphEnabled), typeof(bool), typeof(SettingsWindow),
        new PropertyMetadata(false, (d, e) => ((SettingsWindow)d).OnGraphEnabledChanged((bool)e.NewValue)));

    /// <summary>The "graph" field, as a switch on the Appearance page.</summary>
    public bool GraphEnabled
    {
        get => (bool)GetValue(GraphEnabledProperty);
        set => SetValue(GraphEnabledProperty, value);
    }

    public SettingsWindow(AppController app)
    {
        _app = app;
        _s = SettingsStore.Clone(app.Settings);
        InitializeComponent();
        _pages = [PageOverview, PageAppearance, PageFields, PageDetection, PageSessions, PageGeneral, PageAbout];

        LogoImage.Source = Brand.Symbol;
        LockupImage.Source = LoadAsset("lockup.png");
        SignatureBtn.Content = $"psz // v{AppPaths.Version}";
        AboutVersion.Text = $"v{AppPaths.Version}";
        FontCombo.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(x => x).ToList();
        WeightCombo.ItemsSource = new[] { "Light", "Normal", "Medium", "SemiBold", "Bold", "ExtraBold", "Black" };
        BuiltInText.Text = string.Join(", ", FieldCatalog.BuiltInBlacklist);
        BuildPositionGrid();
        WhiteList.ItemsSource = _white;
        BlackList.ItemsSource = _black;
        AiProcList.ItemsSource = _aiProcs;

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };

        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _liveTimer.Tick += (_, _) => LiveTick();
        _liveTimer.Start();
        Closed += (_, _) =>
        {
            _liveTimer.Stop();
            Loc.Changed -= OnLanguageChanged;
            if (_saveTimer.IsEnabled) { _saveTimer.Stop(); SaveNow(); }
        };
        Loc.Changed += OnLanguageChanged;

        // Any edit anywhere schedules a save.
        AddHandler(TextBoxBase.TextChangedEvent, new RoutedEventHandler(OnEdited));
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnEdited));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(OnEdited));
        AddHandler(RangeBase.ValueChangedEvent, new RoutedEventHandler(OnEdited));
        AddHandler(Selector.SelectionChangedEvent, new RoutedEventHandler(OnEdited));

        PreviewActive.Checked += (_, _) => UpdatePreview();
        PreviewIdle.Checked += (_, _) => UpdatePreview();
        PreviewAi.Checked += (_, _) => UpdatePreview();

        LoadIntoUi();
        NavOverview.IsChecked = true;
        LiveTick();
    }

    private static BitmapImage LoadAsset(string name)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.UriSource = new Uri($"pack://application:,,,/Assets/{name}");
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.EndInit();
        img.Freeze();
        return img;
    }

    private void LoadIntoUi()
    {
        _loading = true;
        DataContext = null;
        DataContext = _s;
        BindEditedCard();
        _groups = new ObservableCollection<GroupRow>((_editAi ? _s.AiGroups! : _s.Groups).Select(g => new GroupRow(g)));
        GroupList.ItemsSource = _groups;
        _white.Clear(); foreach (var w in _s.Detection.Whitelist) _white.Add(w);
        _black.Clear(); foreach (var b in _s.Detection.Blacklist) _black.Add(b);
        _aiProcs.Clear(); foreach (var p in _s.Ai.Processes) _aiProcs.Add(p);
        HotkeyBox.Text = HotkeyService.Describe(_s.Hotkey);
        (_s.General.MemoryUnit == "MB" ? UnitMb : UnitGb).IsChecked = true;
        GraphEnabled = GraphField()?.Enabled == true;
        LoadChoices();
        foreach (var rb in PositionGrid.Children.OfType<RadioButton>())
            rb.IsChecked = (Corner)rb.Tag == EA.Corner;
        _loading = false;
        UpdatePreview();
    }

    /// <summary>Lists whose texts depend on the language (monitors, scenes, languages, presets, sidebar subtitle).</summary>
    private void LoadChoices()
    {
        bool was = _loading;
        _loading = true;
        SidebarSub.Text = $"{Loc.T("side.sub")} • v{AppPaths.Version}";
        LoadMonitorChoices();
        _gpuListKey = "";
        LoadGpuChoices();

        var scenes = new List<Choice> { new(Loc.T("scene.neon"), "neon"), new(Loc.T("scene.bright"), "bright"), new(Loc.T("scene.dark"), "dark") };
        var scene = (SceneCombo.SelectedItem as Choice)?.Value ?? "neon";
        SceneCombo.ItemsSource = scenes;
        SceneCombo.SelectedItem = scenes.First(x => x.Value == scene);

        var langs = new List<Choice> { new(Loc.T("lang.auto"), "auto"), new("Magyar", "hu"), new("English", "en") };
        LanguageCombo.ItemsSource = langs;
        LanguageCombo.SelectedItem = langs.FirstOrDefault(x => x.Value == _s.General.Language) ?? langs[0];

        PresetPanel.Children.Clear();
        foreach (var id in Presets.All)
        {
            var b = new Button { Style = (Style)FindResource("Chip"), Content = Loc.T("preset." + id), Tag = id };
            b.Click += Preset_Click;
            PresetPanel.Children.Add(b);
        }
        foreach (var rb in PositionGrid.Children.OfType<RadioButton>())
            rb.ToolTip = Loc.T("pos." + rb.Tag);
        _loading = was;
        ApplyScene();
    }

    private void OnLanguageChanged()
    {
        SyncCollections();
        LoadIntoUi(); // field and group descriptions are created per language
    }

    // ------------------------------------------------------------------ navigation

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_pages.Length == 0) return;
        var index = Nav.Children.IndexOf((UIElement)sender);
        for (int i = 0; i < _pages.Length; i++) _pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        if (sender == NavAppearance) GraphEnabled = GraphField()?.Enabled == true;
        LiveTick();
    }

    private void GoAppearance_Click(object sender, RoutedEventArgs e) => NavAppearance.IsChecked = true;
    private void Signature_Click(object sender, RoutedEventArgs e) => NavAbout.IsChecked = true;

    // ------------------------------------------------------------------ saving

    private void OnEdited(object? sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var src = e.OriginalSource;
        if (src == RunningList || src == WhiteList || src == BlackList || src == AiProcList || src == SceneCombo || src == LanguageCombo || src == PreviewSceneToggle) return;
        if (src is RadioButton rb && (rb == PreviewActive || rb == PreviewIdle || rb == PreviewAi || rb.GroupName is "nav" or "profA" or "profF")) return;
        if (src == GpuCombo) return; // saved by its own handler
        if (src == OverlayEnabledToggle) return;
        _saveTimer.Stop();
        _saveTimer.Start();
        UpdatePreview();
    }

    private void SaveNow()
    {
        if (HasErrors(this))
        {
            SaveStatus.Text = Loc.T("save.error");
            SaveStatus.Foreground = (Brush)FindResource("Danger");
            return;
        }
        SyncCollections();
        _app.SaveSettings(SettingsStore.Clone(_s));
        SaveStatus.Text = Loc.F("save.ok", DateTime.Now.ToString("HH:mm:ss"));
        SaveStatus.Foreground = (Brush)FindResource("Muted");
        HotkeyError.Text = _app.HotkeyError ?? "";
    }

    private void SyncCollections()
    {
        foreach (var g in _groups) g.Sync();
        var edited = _groups.Select(g => g.Setting).ToList();
        if (_editAi) _s.AiGroups = edited; else _s.Groups = edited;
        _s.Detection.Whitelist = _white.ToList();
        _s.Detection.Blacklist = _black.ToList();
        _s.Ai.Processes = _aiProcs.ToList();
    }

    private static bool HasErrors(DependencyObject root)
    {
        if (Validation.GetHasError(root)) return true;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (HasErrors(VisualTreeHelper.GetChild(root, i))) return true;
        return false;
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
        UpdatePreview();
    }

    /// <summary>Re-reads every binding after a change made in code (colour picker, preset).</summary>
    private void Rebind()
    {
        _loading = true;
        DataContext = null;
        DataContext = _s;
        BindEditedCard();
        _loading = false;
        ScheduleSave();
    }

    // ------------------------------------------------------------------ edited card (game or AI)

    /// <summary>Points the Appearance page at the edited card and shows only the rows that card has.</summary>
    private void BindEditedCard()
    {
        AppearancePanel.DataContext = _s.ForState(_editAi ? OverlayState.Ai : OverlayState.Active);
        var gameOnly = _editAi ? Visibility.Collapsed : Visibility.Visible;
        IdleMonLabel.Visibility = IdleMonRow.Visibility = gameOnly;
        IdleColorBtn.Visibility = IdleOpacityLabel.Visibility = IdleOpacitySlider.Visibility = IdleOpacityValue.Visibility = gameOnly;
        ActiveMonLabel.Text = Loc.T(_editAi ? "app.mon.ai" : "app.mon.active");
        ActiveOpacityLabel.Text = Loc.T(_editAi ? "app.opacity.ai" : "app.opacity.active");
    }

    private void Profile_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || _loading) return;
        bool ai = sender == EditAiA || sender == EditAiF;
        if (ai == _editAi) return;
        SyncCollections(); // keeps the fields of the card we leave
        _editAi = ai;
        _loading = true;
        (ai ? EditAiA : EditGameA).IsChecked = true;
        (ai ? EditAiF : EditGameF).IsChecked = true;
        (ai ? PreviewAi : PreviewActive).IsChecked = true;
        _loading = false;
        LoadIntoUi();
    }

    // ------------------------------------------------------------------ live data

    private void LiveTick()
    {
        UpdatePreview();
        var d = _app.Detector;
        bool active = d.State == OverlayState.Active;
        var game = OverlayModelBuilder.StripExe(d.GameName ?? "?");

        OverlayEnabledToggle.IsChecked = !_app.OverlayHidden;
        var aiText = _app.OverlayState == OverlayState.Ai ? $"AI: {OverlayModelBuilder.StripExe(_app.Ai.ProcessName ?? "?")}" : null;
        SideStatus.Text = $"{Loc.T("side.running")} • {(active ? game : aiText ?? Loc.T("side.nogame"))}";

        if (PageOverview.IsVisible)
        {
            var sn = _app.Sensors;
            OvGame.Text = active ? game : Loc.T("ov.nogame");
            OvFps.Text = active ? _app.LastModel?.Values.GetValueOrDefault(F.Fps) ?? "--" : "--";
            OvGpu.Text = $"{Fmt(sn.GpuTempC, "°C")} · {Fmt(sn.GpuLoadPct, "%")}";
            OvCpu.Text = $"{Fmt(sn.CpuTempC, "°C")} · {Fmt(sn.CpuLoadPct, "%")}";
            RefreshDiagnostics();
        }
        if (PageDetection.IsVisible)
        {
            StateText.Text = active ? Loc.F("det.state.game", game)
                : _app.OverlayState == OverlayState.Ai ? Loc.F("det.state.ai", OverlayModelBuilder.StripExe(_app.Ai.ProcessName ?? "?"))
                : Loc.T("det.state.none");
            RefreshAiState();
            RefreshRunning();
        }
        if (PageGeneral.IsVisible)
        {
            RefreshTask();
            LoadGpuChoices();
        }
    }

    private static string Fmt(double? v, string unit) => v is { } x ? $"{Math.Round(x):0}{unit}" : "--";

    private sealed record RunningRow(string Name, string Fps, string Gpu, string Status);

    private void RefreshRunning()
    {
        var selected = (RunningList.SelectedItem as RunningRow)?.Name;
        var rows = _app.Aggregator.Candidates()
            .Where(c => c.Fps > 0)
            .GroupBy(c => c.ProcessName, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.MaxBy(c => c.Fps))
            .OrderByDescending(c => c.GpuBusyPct ?? 0).ThenByDescending(c => c.Fps)
            .Select(c => new RunningRow(c.ProcessName, $"{c.Fps:0}", c.GpuBusyPct is { } g ? $"{g:0}%" : "--",
                _app.Detector.GamePid == c.ProcessId ? Loc.T("det.st.game")
                : _app.Detector.IsWhitelisted(c.ProcessName) ? Loc.T("det.st.white")
                : _app.Detector.IsBlacklisted(c.ProcessName) ? Loc.T("det.st.black")
                : ""))
            .ToList();
        RunningList.ItemsSource = rows;
        if (selected is not null) RunningList.SelectedItem = rows.FirstOrDefault(r => r.Name == selected);
    }

    private void RefreshDiagnostics()
    {
        DiagElevated.Text = Elevation.IsElevated ? Loc.T("diag.yes") : Loc.T("diag.elevated.no");
        DiagPresentMon.Text = _app.FrameStatus switch
        {
            FrameSourceStatus.Running => Loc.T("diag.ok"),
            FrameSourceStatus.Starting => Loc.T("diag.starting"),
            FrameSourceStatus.NoPermission => Loc.T("diag.noperm"),
            FrameSourceStatus.Failed => Loc.T("diag.failed"),
            _ => Loc.T("diag.stopped"),
        };
        DiagPawnIo.Text = _app.Sensors.CpuTempC is not null ? Loc.T("diag.ok")
            : !Elevation.IsElevated ? Loc.T("diag.pawnio.elev")
            : Loc.T("diag.pawnio.missing");
        DiagGpu.Text = _app.Sensors.GpuName ?? "--";
    }

    private void RefreshTask()
    {
        TaskStatus.Text = Elevation.IsElevated
            ? (TaskSchedulerService.Exists() ? Loc.T("task.exists") : Loc.T("task.missing"))
            : Loc.T("task.noelev");
        RecreateTaskBtn.IsEnabled = Elevation.IsElevated;
        HotkeyError.Text = _app.HotkeyError ?? "";
    }

    // ------------------------------------------------------------------ preview

    private void UpdatePreview()
    {
        if (!IsInitialized || !PageAppearance.IsVisible) return;
        SyncCollections();
        bool active = PreviewActive.IsChecked == true;
        bool ai = PreviewAi.IsChecked == true;
        var sensors = _app.Sensors;
        if (sensors.GpuLoadPct is null) sensors = SampleSensors;
        AiContext? aiContext = null;
        if (ai)
        {
            // Real values where the card gives them, samples for the rest, so every AI row has something to show.
            sensors = sensors with
            {
                GpuMemCtrlLoadPct = sensors.GpuMemCtrlLoadPct is > 5 ? sensors.GpuMemCtrlLoadPct : SampleSensors.GpuMemCtrlLoadPct,
                GpuPowerLimitW = sensors.GpuPowerLimitW ?? SampleSensors.GpuPowerLimitW,
                GpuThrottleReasons = sensors.GpuThrottleReasons ?? SampleSensors.GpuThrottleReasons,
                GpuPState = sensors.GpuPState ?? SampleSensors.GpuPState,
                PcieRxMBs = sensors.PcieRxMBs ?? SampleSensors.PcieRxMBs,
                PcieTxMBs = sensors.PcieTxMBs ?? SampleSensors.PcieTxMBs,
                GpuProcesses = sensors.GpuProcesses.Any(p => p.DedicatedMb >= 1024) ? sensors.GpuProcesses : SampleSensors.GpuProcesses,
            };
            var t = _previewClock.Elapsed.TotalSeconds;
            var hist = new double[240];
            for (int i = 0; i < hist.Length; i++)
            {
                var x = (t * 4 + i) / 6.0;
                hist[i] = Math.Clamp(78 + 14 * Math.Sin(x) + 6 * Math.Sin(x * 3.7), 0, 100);
            }
            var models = _app.Models.Count > 0 ? _app.Models : [new LoadedModel("Ollama", "llama3.1:8b", 5.6, 5.6)];
            aiContext = new AiContext(_app.Ai.ProcessName ?? "ollama.exe", models, TimeSpan.FromMinutes(12.5), 48.6, hist);
        }

        FrameStats? stats = null;
        if (active)
        {
            // Synthetic 144 FPS stream with a periodic stutter, so the graph has something to show.
            var t = _previewClock.Elapsed.TotalSeconds;
            var n = (int)(144 * Math.Clamp(_s.Appearance.GraphSeconds, 1, 10));
            var ft = new double[n];
            for (int i = 0; i < n; i++)
            {
                var x = t * 144 + i;
                ft[i] = 6.94 + 0.6 * Math.Sin(x / 9.0) + ((int)x % 97 == 0 ? 14 : 0);
            }
            stats = new FrameStats(144, 6.9, 118, 96, 9.4, 100_000, 694_000, ft);
        }
        var model = OverlayModelBuilder.Build(active ? OverlayState.Active : ai ? OverlayState.Ai : OverlayState.Idle,
            active ? "Game.exe" : null, null, stats, 0, 0, TimeSpan.FromMinutes(42.3), sensors,
            FrameSourceStatus.Running, _s.General, DateTime.Now, aiContext);
        if (active)
        {
            var v = new Dictionary<string, string>(model.Values) { [F.AvgFps] = "141" };
            model = model with { Values = v };
        }
        Preview.SetModel(model, _s);

        // Show the overlay at the chosen grid point inside the preview box.
        var (col, row) = Overlay.OverlayPlacement.Cell(_s.ForState(model.State).Appearance.Corner);
        PreviewFit.HorizontalAlignment = col == 0 ? HorizontalAlignment.Left : col == 1 ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        PreviewFit.VerticalAlignment = row == 0 ? VerticalAlignment.Top : row == 1 ? VerticalAlignment.Center : VerticalAlignment.Bottom;
    }

    private void PreviewScene_Changed(object sender, RoutedEventArgs e) => ApplyScene();

    private void ApplyScene()
    {
        if (!IsInitialized) return;
        PreviewBox.Background = PreviewSceneToggle.IsChecked == true
            ? PreviewScenes.Get((SceneCombo.SelectedItem as Choice)?.Value ?? "neon")
            : (Brush)FindResource("InsetBg");
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not string id) return;
        EA.ApplyLook(Presets.Get(id));
        Rebind();
    }

    private void ThemeColor_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.CommandParameter is not string prop) return;
        var p = typeof(AppearanceSettings).GetProperty(prop);
        if (p is null) return;
        if (PickColor(p.GetValue(EA) as string) is { } hex)
        {
            p.SetValue(EA, hex);
            Rebind();
        }
    }

    // ------------------------------------------------------------------ graph switch

    private FieldRow? GraphField() => _groups.FirstOrDefault(g => g.Setting.Id == "graph")?.Fields.FirstOrDefault();

    private void OnGraphEnabledChanged(bool on)
    {
        if (_loading || GraphField() is not { } f || f.Enabled == on) return;
        f.Enabled = on;
        ScheduleSave();
    }

    // ------------------------------------------------------------------ overlay switch

    private void OverlayEnabled_Click(object sender, RoutedEventArgs e)
    {
        _app.ToggleOverlay();
        OverlayEnabledToggle.IsChecked = !_app.OverlayHidden;
    }

    // ------------------------------------------------------------------ monitor and position

    private sealed record Choice(string Text, string Value);
    private const string Hidden = "hidden";

    private void BuildPositionGrid()
    {
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
            {
                var corner = Overlay.OverlayPlacement.FromCell(col, row);
                var rb = new RadioButton { Style = (Style)FindResource("CellRadio"), GroupName = "position", Tag = corner };
                rb.Checked += (_, _) =>
                {
                    if (_loading) return;
                    EA.Corner = corner;
                };
                PositionGrid.Children.Add(rb);
            }
    }

    private void LoadMonitorChoices()
    {
        var monitors = Overlay.Monitors.All();
        var a = EA;

        // The AI card has no game window to follow: main monitor or a chosen one, and no idle row.
        var first = _editAi ? new Choice(Loc.T("mon.primary"), MonitorChoice.Primary) : new Choice(Loc.T("mon.game"), MonitorChoice.Game);
        var active = new List<Choice> { first };
        active.AddRange(monitors.Select(m => new Choice(m.Label, m.DeviceName)));
        if (a.ActiveMonitor != first.Value && !active.Any(x => x.Value == a.ActiveMonitor))
            active.Add(new Choice(Loc.F("mon.missing", a.ActiveMonitor), a.ActiveMonitor));
        ActiveMonitorCombo.ItemsSource = active;
        ActiveMonitorCombo.SelectedItem = active.FirstOrDefault(x => x.Value == a.ActiveMonitor) ?? active[0];

        var idle = new List<Choice> { new(Loc.T("mon.primary"), MonitorChoice.Primary) };
        idle.AddRange(monitors.Select(m => new Choice(m.Label, m.DeviceName)));
        idle.Add(new Choice(Loc.T("mon.hidden"), Hidden));
        if (a.IdleMonitor != MonitorChoice.Primary && !idle.Any(x => x.Value == a.IdleMonitor))
            idle.Insert(idle.Count - 1, new Choice(Loc.F("mon.missing", a.IdleMonitor), a.IdleMonitor));
        IdleMonitorCombo.ItemsSource = idle;
        IdleMonitorCombo.SelectedItem = a.ShowWhenIdle ? idle.First(x => x.Value == a.IdleMonitor) : idle.Last();
    }

    private void ActiveMonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ActiveMonitorCombo.SelectedItem is not Choice c) return;
        EA.ActiveMonitor = c.Value;
    }

    private void IdleMonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || IdleMonitorCombo.SelectedItem is not Choice c) return;
        if (c.Value == Hidden)
        {
            EA.ShowWhenIdle = false;
        }
        else
        {
            EA.ShowWhenIdle = true;
            EA.IdleMonitor = c.Value;
        }
    }

    private void Identify_Click(object sender, RoutedEventArgs e) => IdentifyWindow.ShowAll();

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageCombo.SelectedItem is not Choice c || c.Value == _s.General.Language) return;
        _s.General.Language = c.Value;
        SaveNow();
        Loc.Apply(c.Value); // raises Changed → OnLanguageChanged reloads the lists
    }

    private static readonly SensorSnapshot SampleSensors = new()
    {
        CpuLoadPct = 42, CpuMaxCoreLoadPct = 88, CpuTempC = 59, CpuPowerW = 85, CpuClockMhz = 4810,
        GpuLoadPct = 96, GpuTempC = 68, GpuHotspotC = 84, GpuMemTempC = 76, GpuPowerW = 285, GpuClockMhz = 1980,
        VramUsedMb = 11468, VramTotalMb = 16303, RamUsedGb = 14.8, RamLoadPct = 46, RamTotalGb = 31.9,
        GpuMemCtrlLoadPct = 71, GpuPowerLimitW = 300, GpuThrottleReasons = NvmlSource.SwPowerCap, GpuPState = 0,
        PcieRxMBs = 3.2, PcieTxMBs = 0.4,
        GpuProcesses = [new(1, "ollama.exe", 6034, 92), new(2, "python.exe", 2150, 4), new(3, "chrome.exe", 410, 2)],
    };

    // ------------------------------------------------------------------ field list: order, colour, drag & drop

    private static T? Ctx<T>(object sender) where T : class => (sender as FrameworkElement)?.DataContext as T;

    private GroupRow? GroupOf(FieldRow row) => _groups.FirstOrDefault(g => g.Fields.Contains(row));

    private void FieldUp_Click(object sender, RoutedEventArgs e) => MoveField(Ctx<FieldRow>(sender), -1);
    private void FieldDown_Click(object sender, RoutedEventArgs e) => MoveField(Ctx<FieldRow>(sender), +1);

    private void MoveField(FieldRow? row, int delta)
    {
        if (row is null || GroupOf(row) is not { } g) return;
        var i = g.Fields.IndexOf(row);
        var j = i + delta;
        if (j < 0 || j >= g.Fields.Count) return;
        g.Fields.Move(i, j);
        ScheduleSave();
    }

    private void GroupUp_Click(object sender, RoutedEventArgs e) => MoveGroup(Ctx<GroupRow>(sender), -1);
    private void GroupDown_Click(object sender, RoutedEventArgs e) => MoveGroup(Ctx<GroupRow>(sender), +1);

    private void MoveGroup(GroupRow? g, int delta)
    {
        if (g is null) return;
        var i = _groups.IndexOf(g);
        var j = i + delta;
        if (j < 0 || j >= _groups.Count) return;
        _groups.Move(i, j);
        ScheduleSave();
    }

    private void FieldColor_Click(object sender, RoutedEventArgs e)
    {
        if (Ctx<FieldRow>(sender) is not { } row) return;
        if (PickColor(row.Color ?? EA.ActiveColor) is { } hex) { row.Color = hex; ScheduleSave(); }
    }

    private void FieldColorClear_Click(object sender, RoutedEventArgs e)
    {
        if (Ctx<FieldRow>(sender) is not { } row) return;
        row.Color = null;
        ScheduleSave();
    }

    private static string? PickColor(string? startHex)
    {
        using var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true, AnyColor = true };
        if (Overlay.OverlayView.ParseBrush(startHex) is { } b)
            dlg.Color = System.Drawing.Color.FromArgb(b.Color.R, b.Color.G, b.Color.B);
        return dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK
            ? $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}"
            : null;
    }

    private Point _dragStart;
    private FieldRow? _dragRow;

    private void DragHandle_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragRow = Ctx<FieldRow>(sender);
        _dragStart = e.GetPosition(this);
        if (sender is UIElement el)
        {
            el.PreviewMouseMove -= DragHandle_MouseMove;
            el.PreviewMouseMove += DragHandle_MouseMove;
        }
        e.Handled = true;
    }

    private void DragHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragRow is null || e.LeftButton != MouseButtonState.Pressed) return;
        var d = e.GetPosition(this) - _dragStart;
        if (Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var row = _dragRow;
        _dragRow = null;
        DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(FieldRow), row), DragDropEffects.Move);
    }

    private void FieldList_DragOver(object sender, DragEventArgs e)
    {
        var row = e.Data.GetData(typeof(FieldRow)) as FieldRow;
        var list = sender as ListBox;
        e.Effects = row is not null && list?.ItemsSource is ObservableCollection<FieldRow> items && items.Contains(row)
            ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void FieldList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(FieldRow)) is not FieldRow row || sender is not ListBox list ||
            list.ItemsSource is not ObservableCollection<FieldRow> items || !items.Contains(row)) return;

        // Find the row under the cursor.
        var target = (e.OriginalSource as DependencyObject) is { } src ? FindAncestor<ListBoxItem>(src)?.DataContext as FieldRow : null;
        var from = items.IndexOf(row);
        var to = target is null ? items.Count - 1 : items.IndexOf(target);
        if (from != to && to >= 0) { items.Move(from, to); ScheduleSave(); }
    }

    private static T? FindAncestor<T>(DependencyObject d) where T : DependencyObject
    {
        while (d is not null and not T) d = VisualTreeHelper.GetParent(d);
        return d as T;
    }

    /// <summary>The inner lists must not swallow the mouse wheel of the outer scroll viewer.</summary>
    private void List_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not UIElement el) return;
        e.Handled = true;
        var args = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = sender };
        (VisualTreeHelper.GetParent(el) as UIElement)?.RaiseEvent(args);
    }

    private void Unit_Checked(object sender, RoutedEventArgs e)
    {
        _s.General.MemoryUnit = UnitMb.IsChecked == true ? "MB" : "GB";
    }

    // ------------------------------------------------------------------ detection lists

    private void AddTo(ObservableCollection<string> list, string? name, ObservableCollection<string>? other = null)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var n = GameDetector.Normalize(name);
        if (!list.Any(x => string.Equals(GameDetector.Normalize(x), n, StringComparison.OrdinalIgnoreCase))) list.Add(n);
        if (other is not null)
            foreach (var x in other.Where(x => string.Equals(GameDetector.Normalize(x), n, StringComparison.OrdinalIgnoreCase)).ToList())
                other.Remove(x);
        ScheduleSave();
    }

    private void AddAiProc_Click(object sender, RoutedEventArgs e) { AddTo(_aiProcs, AiProcInput.Text); AiProcInput.Clear(); }
    private void AiProcInput_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) AddAiProc_Click(sender, e); }

    private void RemoveAiProc_Click(object sender, RoutedEventArgs e)
    {
        if (AiProcList.SelectedItem is string s) { _aiProcs.Remove(s); ScheduleSave(); }
    }

    /// <summary>Live line under the AI switch: what runs on the GPU and which model is loaded.</summary>
    private void RefreshAiState()
    {
        var sn = _app.Sensors;
        var top = OverlayModelBuilder.TopVram(sn.GpuProcesses);
        var models = _app.Models.Count > 0 ? string.Join(", ", _app.Models.Select(m => $"{m.Name} ({m.Server})")) : Loc.T("ai.nomodel");
        AiStateText.Text = $"{Loc.T("ai.now")}: {(_app.OverlayState == OverlayState.Ai ? Loc.T("ai.on") : Loc.T("ai.off"))}\n" +
                           $"{Loc.T("ai.top")}: {top}\n{Loc.T("ai.models")}: {models}";
    }

    // ------------------------------------------------------------------ GPU choice

    private void LoadGpuChoices()
    {
        var gpus = _app.Gpus;
        var key = string.Join("|", gpus.Select(g => g.Id)) + "|" + Loc.T("gen.gpu.auto") + "|" + _s.General.GpuSelection;
        var cpu = _app.Sensors.CpuName;
        CpuInfoText.Text = cpu is null ? "" : $"CPU: {cpu}";
        if (key == _gpuListKey) return;
        _gpuListKey = key;

        bool was = _loading;
        _loading = true;
        var items = new List<Choice> { new(Loc.T("gen.gpu.auto"), SensorMap.AutoGpu) };
        items.AddRange(gpus.Select(g => new Choice($"{g.Name}{(g.Integrated ? " · " + Loc.T("gen.gpu.integrated") : "")}", g.Id)));
        var sel = _s.General.GpuSelection;
        if (sel != SensorMap.AutoGpu && !items.Any(x => x.Value == sel))
            items.Add(new Choice(Loc.F("gen.gpu.missing", sel), sel));
        GpuCombo.ItemsSource = items;
        GpuCombo.SelectedItem = items.First(x => x.Value == sel);
        _loading = was;
    }

    private void GpuCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || GpuCombo.SelectedItem is not Choice c || c.Value == _s.General.GpuSelection) return;
        _s.General.GpuSelection = c.Value;
        _gpuListKey = "";
        ScheduleSave();
    }

    private void AddWhite_Click(object sender, RoutedEventArgs e) { AddTo(_white, WhiteInput.Text, _black); WhiteInput.Clear(); }
    private void AddBlack_Click(object sender, RoutedEventArgs e) { AddTo(_black, BlackInput.Text, _white); BlackInput.Clear(); }
    private void WhiteInput_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) AddWhite_Click(sender, e); }
    private void BlackInput_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) AddBlack_Click(sender, e); }

    private void RemoveWhite_Click(object sender, RoutedEventArgs e)
    {
        if (WhiteList.SelectedItem is string s) { _white.Remove(s); ScheduleSave(); }
    }

    private void RemoveBlack_Click(object sender, RoutedEventArgs e)
    {
        if (BlackList.SelectedItem is string s) { _black.Remove(s); ScheduleSave(); }
    }

    private void AddRunningToWhite_Click(object sender, RoutedEventArgs e)
    {
        if (RunningList.SelectedItem is RunningRow r) AddTo(_white, r.Name, _black);
    }

    private void AddRunningToBlack_Click(object sender, RoutedEventArgs e)
    {
        if (RunningList.SelectedItem is RunningRow r) AddTo(_black, r.Name, _white);
    }

    // ------------------------------------------------------------------ general

    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin or Key.Tab) return;
        if (key == Key.Escape) { HotkeyBox.Text = HotkeyService.Describe(_s.Hotkey); return; }
        var mods = Keyboard.Modifiers;
        bool isFKey = key >= Key.F1 && key <= Key.F24;
        if (mods == ModifierKeys.None && !isFKey && key is not (Key.Scroll or Key.Pause or Key.Insert))
        {
            HotkeyError.Text = Loc.T("hotkey.needmod");
            return;
        }
        _s.Hotkey = new HotkeySettings { Modifiers = (int)mods, Key = key.ToString() };
        HotkeyBox.Text = HotkeyService.Describe(_s.Hotkey);
        HotkeyError.Text = "";
        ScheduleSave();
    }

    private void RecreateTask_Click(object sender, RoutedEventArgs e)
    {
        _app.RecreateTask();
        TaskStatus.Text = Loc.T("task.created");
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, Loc.T("reset.ask"), Loc.T("reset.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var lang = _s.General.Language;
        _s = new AppSettings { General = { FirstRunDone = true, Language = lang } };
        _s = SettingsStore.Sanitize(_s);
        LoadIntoUi();
        SaveNow();
    }

    private void OpenSessions_Click(object sender, RoutedEventArgs e) => _app.ShowSessions();

    private void OpenSessionsFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.SessionsDir);
    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.DataDir);

    public static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e) => _app.Exit();

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
