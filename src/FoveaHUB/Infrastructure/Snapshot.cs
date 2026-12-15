using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FoveaHub.Collection;
using FoveaHub.Detection;
using FoveaHub.Overlay;
using FoveaHub.Settings;

namespace FoveaHub.Infrastructure;

/// <summary>--snapshot &lt;dir&gt;: renders the overlay in several configurations to PNG files (visual self-check), then exits.</summary>
public static class Snapshot
{
    /// <summary>
    /// --ui-snapshot &lt;dir&gt; [waitSeconds]: with the app running, waits (e.g. for a demo session to be recorded),
    /// then screen-captures every settings tab and the sessions window, then exits.
    /// </summary>
    public static async void RunUi(AppController app, string dir, int waitSeconds)
    {
        Directory.CreateDirectory(dir);
        await Task.Delay(TimeSpan.FromSeconds(Math.Max(2, waitSeconds)));
        while (app.Detector.State == OverlayState.Active) await Task.Delay(500);
        await Task.Delay(1500);

        app.ShowSettings();
        var settings = Application.Current.Windows.OfType<UI.SettingsWindow>().First();
        settings.Topmost = true; // a background process cannot always take the foreground; topmost guarantees we capture our window
        await Task.Delay(3000);
        var nav = (System.Windows.Controls.Panel)settings.FindName("Nav");
        var navItems = nav.Children.OfType<System.Windows.Controls.RadioButton>().ToList();
        for (int i = 0; i < navItems.Count; i++)
        {
            navItems[i].IsChecked = true;
            await Task.Delay(1500);
            await CaptureScreen(settings, Path.Combine(dir, $"settings_{i}.png"));
            if (i == 1 && settings.FindName("PageAppearance") is System.Windows.Controls.ScrollViewer sv)
            {
                sv.ScrollToEnd();
                await Task.Delay(800);
                await CaptureScreen(settings, Path.Combine(dir, "settings_1_bottom.png"));
                sv.ScrollToHome();
            }
        }
        // the AI card on the Appearance and Fields pages, then back to the game card
        ((System.Windows.Controls.RadioButton)settings.FindName("EditAiA")).IsChecked = true;
        navItems[1].IsChecked = true;
        await Task.Delay(1500);
        await CaptureScreen(settings, Path.Combine(dir, "settings_1_ai.png"));
        navItems[2].IsChecked = true;
        await Task.Delay(1000);
        await CaptureScreen(settings, Path.Combine(dir, "settings_2_ai.png"));
        ((System.Windows.Controls.RadioButton)settings.FindName("EditGameF")).IsChecked = true;
        await Task.Delay(500);

        // the other language, through the language combo (items: auto, hu, en), then back to auto
        var langCombo = (System.Windows.Controls.ComboBox)settings.FindName("LanguageCombo");
        langCombo.SelectedIndex = Loc.Lang == "hu" ? 2 : 1;
        navItems[1].IsChecked = true;
        await Task.Delay(1500);
        await CaptureScreen(settings, Path.Combine(dir, $"settings_1_{Loc.Lang}.png"));
        navItems[0].IsChecked = true;
        await Task.Delay(800);
        await CaptureScreen(settings, Path.Combine(dir, $"settings_0_{Loc.Lang}.png"));
        langCombo.SelectedIndex = 0;
        await Task.Delay(500);        foreach (var (w, n) in UI.IdentifyWindow.ShowAll().Select((w, n) => (w, n)))
        {
            await Task.Delay(400);
            await CaptureScreen(w, Path.Combine(dir, $"identify_{n}.png"));
        }
        settings.Close();
        app.ShowSessions();
        await Task.Delay(3000);
        await CaptureScreen(Application.Current.Windows.OfType<UI.SessionsWindow>().First(), Path.Combine(dir, "sessions.png"));
        File.WriteAllText(Path.Combine(dir, "done.txt"), "ok");
        app.Exit();
    }

    /// <summary>Real screen pixels of a window (Mica backdrop and all), without the invisible resize border.</summary>
    private static async Task CaptureScreen(Window w, string file)
    {
        w.Topmost = true;
        w.Activate();
        await Task.Delay(600);
        var hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        if (DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var r, System.Runtime.InteropServices.Marshal.SizeOf<RECT>()) != 0)
            return;
        using var bmp = new System.Drawing.Bitmap(r.Right - r.Left, r.Bottom - r.Top);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
            g.CopyFromScreen(r.Left, r.Top, 0, 0, bmp.Size);
        bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
    public static void Run(string dir)
    {
        Directory.CreateDirectory(dir);
        var sensors = new SensorSnapshot
        {
            CpuLoadPct = 42, CpuMaxCoreLoadPct = 88, CpuTempC = 65, CpuPowerW = 62, CpuClockMhz = 4860,
            GpuLoadPct = 87, GpuTempC = 71, GpuMemTempC = 76, GpuPowerW = 245, GpuClockMhz = 2610,
            VramUsedMb = 11468, VramTotalMb = 16303, RamUsedGb = 14.8, RamLoadPct = 46, RamTotalGb = 31.9,
            GpuMemCtrlLoadPct = 71, GpuPowerLimitW = 300, GpuThrottleReasons = NvmlSource.SwPowerCap, GpuPState = 0,
            PcieRxMBs = 3.2, PcieTxMBs = 0.4,
            GpuProcesses = [new(1, "ollama.exe", 6034, 92), new(2, "python.exe", 2150, 4), new(3, "chrome.exe", 410, 2)],
        };
        var hist = Enumerable.Range(0, 240).Select(i => Math.Clamp(80 + 12 * Math.Sin(i / 6.0) + 6 * Math.Sin(i / 1.7), 0, 100)).ToArray();
        var ai = new AiContext("ollama.exe", [new LoadedModel("Ollama", "llama3.1:8b", 5.6, 5.6)], TimeSpan.FromMinutes(12.5), 48.6, hist);
        var ft = Enumerable.Range(0, 700).Select(i => 6.9 + 0.5 * Math.Sin(i / 9.0) + (i % 150 == 0 ? 18 : 0)).ToArray();
        var stats = new FrameStats(144, 6.9, 98, 71, 9.4, 1000, 6900, ft);

        AppSettings Make(Action<AppSettings>? tweak = null)
        {
            var s = SettingsStore.Sanitize(new AppSettings());
            tweak?.Invoke(s);
            return s;
        }

        void Shot(string name, AppSettings s, OverlayState state)
        {
            var m = OverlayModelBuilder.Build(state, state == OverlayState.Active ? "Cyberpunk2077.exe" : null, 1,
                state == OverlayState.Active ? stats : null, 0, 0, TimeSpan.FromMinutes(42), sensors,
                FrameSourceStatus.Running, s.General, new DateTime(2026, 12, 10, 21, 37, 0), state == OverlayState.Ai ? ai : null);
            var view = new OverlayView();
            view.SetModel(m, s);
            view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = view.DesiredSize;
            view.Arrange(new Rect(size));
            view.SetModel(m, s);

            // Render over half white / half dark so readability on both is visible.
            var w = (int)Math.Max(1, size.Width + 20);
            var h = (int)Math.Max(1, size.Height + 20);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w / 2.0, h));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(30, 40, 25)), null, new Rect(w / 2.0, 0, w / 2.0, h));
                dc.PushOpacity(view.Opacity);
                dc.DrawRectangle(new VisualBrush(view), null, new Rect(10, 10, size.Width, size.Height));
                dc.Pop();
            }
            var bmp = new RenderTargetBitmap(w * 2, h * 2, 192, 192, PixelFormats.Pbgra32);
            bmp.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(dir, name + ".png"));
            enc.Save(fs);
        }

        Shot("0_card_active", Make(), OverlayState.Active);
        Shot("1_card_idle", Make(), OverlayState.Idle);
        Shot("2_all_fields", Make(s => { foreach (var g in s.Groups) foreach (var f in g.Fields) f.Enabled = true; }), OverlayState.Active);
        foreach (var p in Presets.All)
            Shot("3_preset_" + p, Make(s => s.Appearance.ApplyLook(Presets.Get(p))), OverlayState.Active);
        Shot("4_card_no_bg_keep_parts", Make(s => s.Appearance.ShowBackground = false), OverlayState.Active);
        Shot("5_card_no_graph_no_icons", Make(s =>
        {
            s.Groups.First(g => g.Id == "graph").Fields[0].Enabled = false;
            s.Appearance.ShowIcons = false;
            s.Appearance.ShowFooter = false;
        }), OverlayState.Active);
        Shot("6_big_font", Make(s => s.Appearance.FontSizePt = 16), OverlayState.Active);
        Shot("7_ai_card", Make(), OverlayState.Ai);
        Shot("8_ai_all_fields", Make(s => { foreach (var f in s.AiGroups!.First(g => g.Id == "ai").Fields) f.Enabled = true; }), OverlayState.Ai);
        Shot("9_ai_compact", Make(s => s.AiAppearance!.ApplyLook(Presets.Get(Presets.Compact))), OverlayState.Ai);
    }
}
