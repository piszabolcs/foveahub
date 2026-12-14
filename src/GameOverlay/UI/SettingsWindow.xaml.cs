using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GameOverlay.Collection;
using GameOverlay.Detection;
using GameOverlay.Infrastructure;
using GameOverlay.Settings;
using GameOverlay.Startup;

namespace GameOverlay.UI;

/// <summary>
/// Settings: every change is saved 200 ms after the last edit and takes effect on the overlay immediately.
/// A field with an invalid value turns red and nothing is saved until it is fixed.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly AppController _app;
    private AppSettings _s;
    private ObservableCollection<GroupRow> _groups = [];
    private readonly ObservableCollection<string> _white = [];
    private readonly ObservableCollection<string> _black = [];
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _liveTimer;
    private bool _loading;
    private readonly Stopwatch _previewClock = Stopwatch.StartNew();

    public SettingsWindow(AppController app)
    {
        _app = app;
        _s = SettingsStore.Clone(app.Settings);
        InitializeComponent();

        SignatureBtn.Content = $"psz // v{AppPaths.Version}";
        FontCombo.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(x => x).ToList();
        WeightCombo.ItemsSource = new[] { "Light", "Normal", "Medium", "SemiBold", "Bold", "ExtraBold", "Black" };
        BuiltInText.Text = string.Join(", ", FieldCatalog.BuiltInBlacklist);
        BuildPositionGrid();
        WhiteList.ItemsSource = _white;
        BlackList.ItemsSource = _black;

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };

        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _liveTimer.Tick += (_, _) => LiveTick();
        _liveTimer.Start();
        Closed += (_, _) => { _liveTimer.Stop(); if (_saveTimer.IsEnabled) { _saveTimer.Stop(); SaveNow(); } };

        // Any edit anywhere schedules a save.
        AddHandler(TextBoxBase.TextChangedEvent, new RoutedEventHandler(OnEdited));
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnEdited));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(OnEdited));
        AddHandler(RangeBase.ValueChangedEvent, new RoutedEventHandler(OnEdited));
        AddHandler(Selector.SelectionChangedEvent, new RoutedEventHandler(OnEdited));

        PreviewActive.Checked += (_, _) => UpdatePreview();
        PreviewIdle.Checked += (_, _) => UpdatePreview();

        LoadIntoUi();
        LiveTick();
    }

    private void LoadIntoUi()
    {
        _loading = true;
        DataContext = _s;
        _groups = new ObservableCollection<GroupRow>(_s.Groups.Select(g => new GroupRow(g)));
        GroupList.ItemsSource = _groups;
        _white.Clear(); foreach (var w in _s.Detection.Whitelist) _white.Add(w);
        _black.Clear(); foreach (var b in _s.Detection.Blacklist) _black.Add(b);
        HotkeyBox.Text = HotkeyService.Describe(_s.Hotkey);
        (_s.General.MemoryUnit == "MB" ? UnitMb : UnitGb).IsChecked = true;
        LoadMonitorChoices();
        foreach (var rb in PositionGrid.Children.OfType<RadioButton>())
            rb.IsChecked = (Corner)rb.Tag == _s.Appearance.Corner;
        _loading = false;
        UpdatePreview();
    }

    // ------------------------------------------------------------------ saving

    private void OnEdited(object? sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (e.OriginalSource == RunningList || e.OriginalSource == WhiteList || e.OriginalSource == BlackList || e.OriginalSource == Tabs) return;
        if (e.OriginalSource is RadioButton rb && (rb == PreviewActive || rb == PreviewIdle)) return;
        _saveTimer.Stop();
        _saveTimer.Start();
        UpdatePreview();
    }

    private void SaveNow()
    {
        if (HasErrors(this))
        {
            SaveStatus.Text = "Hibás érték (piros mező): nincs mentve.";
            SaveStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));
            return;
        }
        SyncCollections();
        _app.SaveSettings(SettingsStore.Clone(_s));
        SaveStatus.Text = $"Mentve {DateTime.Now:HH:mm:ss}";
        SaveStatus.Foreground = (Brush)FindResource("Muted");
        HotkeyError.Text = _app.HotkeyError ?? "";
    }

    private void SyncCollections()
    {
        foreach (var g in _groups) g.Sync();
        _s.Groups = _groups.Select(g => g.Setting).ToList();
        _s.Detection.Whitelist = _white.ToList();
        _s.Detection.Blacklist = _black.ToList();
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

    // ------------------------------------------------------------------ live data

    private void LiveTick()
    {
        UpdatePreview();
        var d = _app.Detector;
        StateText.Text = d.State == OverlayState.Active
            ? $"Felismert játék: {OverlayModelBuilder.StripExe(d.GameName ?? "?")}"
            : "Jelenleg nincs felismert játék";

        if (Tabs.SelectedIndex == 1) RefreshRunning();
        if (Tabs.SelectedIndex == 3) RefreshDiagnostics();
    }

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
                _app.Detector.GamePid == c.ProcessId ? "▶ ez a játék"
                : _app.Detector.IsWhitelisted(c.ProcessName) ? "fehérlistán"
                : _app.Detector.IsBlacklisted(c.ProcessName) ? "feketelistán"
                : ""))
            .ToList();
        RunningList.ItemsSource = rows;
        if (selected is not null) RunningList.SelectedItem = rows.FirstOrDefault(r => r.Name == selected);
    }

    private void RefreshDiagnostics()
    {
        DiagElevated.Text = Elevation.IsElevated ? "igen" : "nem – CPU hőfok és a feladat kezelése nem elérhető";
        DiagPresentMon.Text = _app.FrameStatus switch
        {
            FrameSourceStatus.Running => "működik",
            FrameSourceStatus.Starting => "indul…",
            FrameSourceStatus.NoPermission => "nincs jog (indítsd rendszergazdaként)",
            FrameSourceStatus.Failed => "hiba, lásd log.txt",
            _ => "leállítva",
        };
        DiagPawnIo.Text = _app.Sensors.CpuTempC is not null ? "működik"
            : !Elevation.IsElevated ? "csak rendszergazdai joggal olvasható"
            : "nem olvasható – telepítsd: winget install namazso.PawnIO";
        DiagGpu.Text = _app.Sensors.GpuName ?? "--";
        TaskStatus.Text = Elevation.IsElevated
            ? (TaskSchedulerService.Exists() ? "Az ütemezett feladat megvan." : "Nincs ütemezett feladat.")
            : "A feladat kezeléséhez rendszergazdai jog kell.";
        RecreateTaskBtn.IsEnabled = Elevation.IsElevated;
        HotkeyError.Text = _app.HotkeyError ?? "";
    }

    private void UpdatePreview()
    {
        if (!IsInitialized) return;
        SyncCollections();
        bool active = PreviewActive.IsChecked == true;
        var sensors = _app.Sensors;
        if (sensors.GpuLoadPct is null) sensors = SampleSensors;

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
            stats = new FrameStats(144, 6.9, 98, 71, 9.4, 100_000, 694_000, ft);
        }
        var model = OverlayModelBuilder.Build(active ? OverlayState.Active : OverlayState.Idle,
            active ? "Játék.exe" : null, null, stats, 0, 0, TimeSpan.FromMinutes(42.3), sensors,
            FrameSourceStatus.Running, _s.General, DateTime.Now);
        if (active)
        {
            var v = new Dictionary<string, string>(model.Values) { [F.AvgFps] = "141" };
            model = model with { Values = v };
        }
        Preview.SetModel(model, _s);

        // Show the overlay at the chosen grid point inside the preview box.
        var (col, row) = Overlay.OverlayPlacement.Cell(_s.Appearance.Corner);
        Preview.HorizontalAlignment = col == 0 ? HorizontalAlignment.Left : col == 1 ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        Preview.VerticalAlignment = row == 0 ? VerticalAlignment.Top : row == 1 ? VerticalAlignment.Center : VerticalAlignment.Bottom;
    }

    // ------------------------------------------------------------------ monitor and position

    private sealed record Choice(string Text, string Value);
    private const string Hidden = "hidden";

    private void BuildPositionGrid()
    {
        var names = new Dictionary<Corner, string>
        {
            [Corner.TopLeft] = "Bal fent", [Corner.TopCenter] = "Fent középen", [Corner.TopRight] = "Jobb fent",
            [Corner.MiddleLeft] = "Bal oldalt középen", [Corner.Center] = "Középen", [Corner.MiddleRight] = "Jobb oldalt középen",
            [Corner.BottomLeft] = "Bal lent", [Corner.BottomCenter] = "Lent középen", [Corner.BottomRight] = "Jobb lent",
        };
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
            {
                var corner = Overlay.OverlayPlacement.FromCell(col, row);
                var rb = new RadioButton { Style = (Style)FindResource("CellRadio"), GroupName = "position", Tag = corner, ToolTip = names[corner] };
                rb.Checked += (_, _) =>
                {
                    if (_loading) return;
                    _s.Appearance.Corner = corner;
                };
                PositionGrid.Children.Add(rb);
            }
    }

    private void LoadMonitorChoices()
    {
        var monitors = Overlay.Monitors.All();
        var a = _s.Appearance;

        var active = new List<Choice> { new("A játék monitorán", MonitorChoice.Game) };
        active.AddRange(monitors.Select(m => new Choice(m.Label, m.DeviceName)));
        if (a.ActiveMonitor != MonitorChoice.Game && !active.Any(x => x.Value == a.ActiveMonitor))
            active.Add(new Choice($"{a.ActiveMonitor} (nincs csatlakoztatva, a fő monitort használja)", a.ActiveMonitor));
        ActiveMonitorCombo.ItemsSource = active;
        ActiveMonitorCombo.SelectedItem = active.First(x => x.Value == a.ActiveMonitor);

        var idle = new List<Choice> { new("A fő monitoron", MonitorChoice.Primary) };
        idle.AddRange(monitors.Select(m => new Choice(m.Label, m.DeviceName)));
        idle.Add(new Choice("Ne látszódjon", Hidden));
        if (a.IdleMonitor != MonitorChoice.Primary && !idle.Any(x => x.Value == a.IdleMonitor))
            idle.Insert(idle.Count - 1, new Choice($"{a.IdleMonitor} (nincs csatlakoztatva, a fő monitort használja)", a.IdleMonitor));
        IdleMonitorCombo.ItemsSource = idle;
        IdleMonitorCombo.SelectedItem = a.ShowWhenIdle ? idle.First(x => x.Value == a.IdleMonitor) : idle.Last();
    }

    private void ActiveMonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ActiveMonitorCombo.SelectedItem is not Choice c) return;
        _s.Appearance.ActiveMonitor = c.Value;
    }

    private void IdleMonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || IdleMonitorCombo.SelectedItem is not Choice c) return;
        if (c.Value == Hidden)
        {
            _s.Appearance.ShowWhenIdle = false;
        }
        else
        {
            _s.Appearance.ShowWhenIdle = true;
            _s.Appearance.IdleMonitor = c.Value;
        }
    }

    private void Identify_Click(object sender, RoutedEventArgs e) => IdentifyWindow.ShowAll();

    private static readonly SensorSnapshot SampleSensors = new()
    {
        CpuLoadPct = 42, CpuMaxCoreLoadPct = 88, CpuTempC = 65, CpuPowerW = 62, CpuClockMhz = 4860,
        GpuLoadPct = 87, GpuTempC = 71, GpuHotspotC = 84, GpuMemTempC = 76, GpuPowerW = 245, GpuClockMhz = 2610,
        VramUsedMb = 6120, RamUsedGb = 18.2, RamLoadPct = 57,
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
        var start = row.Color ?? (PreviewIdle.IsChecked == true ? _s.Appearance.IdleColor : _s.Appearance.ActiveColor);
        if (PickColor(start) is { } hex) { row.Color = hex; ScheduleSave(); }
    }

    private void FieldColorClear_Click(object sender, RoutedEventArgs e)
    {
        if (Ctx<FieldRow>(sender) is not { } row) return;
        row.Color = null;
        ScheduleSave();
    }

    private void PickColor_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.CommandParameter is not TextBox box) return;
        if (PickColor(box.Text) is { } hex) box.Text = hex; // binding updates the setting and triggers the save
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
            HotkeyError.Text = "Használj módosítót (Ctrl, Shift, Alt) vagy F-billentyűt, különben gépelés közben is kapcsolna.";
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
        TaskStatus.Text = "Feladat létrehozva.";
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Minden beállítás visszaáll az alapértékre. Folytatod?", "Alapértékek",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _s = new AppSettings { General = { FirstRunDone = true } };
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

    private void Signature_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
}
