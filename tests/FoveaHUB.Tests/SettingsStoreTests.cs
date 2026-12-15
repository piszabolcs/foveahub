using System.IO;
using FoveaHub.Settings;

namespace FoveaHub.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "FoveaHUBTests_" + Guid.NewGuid().ToString("N"));
    private string PathJson => Path.Combine(_dir, "settings.json");

    public SettingsStoreTests()
    {
        Directory.CreateDirectory(_dir);
        FoveaHub.Infrastructure.AppPaths.DataDir = _dir; // keep the log out of the real %APPDATA%
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void Missing_file_creates_defaults()
    {
        var s = new SettingsStore(PathJson).Load();
        Assert.True(File.Exists(PathJson));
        Assert.Equal(AppSettings.CurrentSchemaVersion, s.SchemaVersion);
        Assert.Equal(11, s.Appearance.FontSizePt);
        Assert.True(s.Appearance.ShowBackground);
        Assert.Equal("auto", s.General.Language);
        Assert.Equal("auto", s.General.GpuSelection);
        Assert.True(s.Ai.Enabled);
        Assert.Equal(20, s.Groups.SelectMany(g => g.Fields).Count(f => f.Enabled)); // 14 card + 6 AI mode
        Assert.Equal(["fps", "graph", "ai", "gpu", "cpu", "vram", "ram", "misc"], s.Groups.Select(g => g.Id));
    }

    [Fact]
    public void Save_and_reload_round_trips_order_labels_and_colours()
    {
        var store = new SettingsStore(PathJson);
        var s = store.Load();
        s.Appearance.ActiveColor = "#FF0000";
        s.Appearance.FontSizePt = 18;
        var gpu = s.Groups.First(g => g.Id == "gpu");
        gpu.Fields.Reverse();
        gpu.Fields[0].Label = "VR";
        gpu.Fields[0].Color = "#123456";
        s.Groups.Reverse();
        store.Save(s);

        var r = new SettingsStore(PathJson).Load();
        Assert.Equal("#FF0000", r.Appearance.ActiveColor);
        Assert.Equal(18, r.Appearance.FontSizePt);
        Assert.Equal("misc", r.Groups[0].Id);
        var rg = r.Groups.First(g => g.Id == "gpu");
        Assert.Equal(F.GpuMemTemp, rg.Fields[0].Id);
        Assert.Equal("VR", rg.Fields[0].Label);
        Assert.Equal("#123456", rg.Fields[0].Color);
    }

    [Fact]
    public void Corrupt_file_is_kept_aside_and_defaults_load()
    {
        File.WriteAllText(PathJson, "{ this is not json");
        var s = new SettingsStore(PathJson).Load();
        Assert.True(File.Exists(Path.Combine(_dir, "settings.bad.json")));
        Assert.Equal(11, s.Appearance.FontSizePt);
    }

    [Fact]
    public void Out_of_range_values_are_clamped_and_unknown_fields_dropped()
    {
        File.WriteAllText(PathJson, """
            { "schemaVersion": 2,
              "appearance": { "fontSizePt": 500, "outlineWidthPx": -3, "backgroundOpacity": 7 },
              "groups": [ { "id": "fps", "title": "X", "fields": [ { "id": "nope", "enabled": true }, { "id": "fps", "enabled": false } ] } ] }
            """);
        var s = new SettingsStore(PathJson).Load();
        Assert.Equal(72, s.Appearance.FontSizePt);
        Assert.Equal(0, s.Appearance.OutlineWidthPx);
        Assert.Equal(1, s.Appearance.BackgroundOpacity);
        var fps = s.Groups.First(g => g.Id == "fps");
        Assert.Equal("X", fps.Title);
        Assert.DoesNotContain(fps.Fields, f => f.Id == "nope");
        Assert.False(fps.Fields.First(f => f.Id == F.Fps).Enabled);
        Assert.Equal(FieldCatalog.Groups.Count, s.Groups.Count); // missing groups appended
        Assert.Equal(FieldCatalog.Fields.Count, s.Groups.Sum(g => g.Fields.Count));
    }

    [Fact]
    public void V2_0_file_gets_the_ai_group_after_the_graph_and_keeps_everything_else()
    {
        File.WriteAllText(PathJson, """
            { "schemaVersion": 2,
              "appearance": { "corner": "middleLeft", "backgroundOpacity": 1 },
              "groups": [
                { "id": "fps", "title": "FPS", "fields": [ { "id": "fps", "enabled": true } ] },
                { "id": "graph", "title": "", "fields": [ { "id": "graph", "enabled": true } ] },
                { "id": "gpu", "title": "GPU", "fields": [ { "id": "gputemp", "enabled": false } ] },
                { "id": "misc", "title": "", "fields": [ { "id": "clock", "enabled": true } ] } ] }
            """);
        var s = new SettingsStore(PathJson).Load();
        Assert.Equal(Corner.MiddleLeft, s.Appearance.Corner);
        Assert.Equal(1, s.Appearance.BackgroundOpacity);
        Assert.Equal(["fps", "graph", "ai", "gpu", "cpu", "vram", "ram", "misc"], s.Groups.Select(g => g.Id)); // missing ones after their predecessor
        Assert.False(s.Groups.First(g => g.Id == "gpu").Fields.First(f => f.Id == F.GpuTemp).Enabled);
        Assert.True(s.Groups.First(g => g.Id == "ai").Fields.First(f => f.Id == F.AiModel).Enabled);
        Assert.Equal("auto", s.General.GpuSelection);
        Assert.Contains("ollama.exe", s.Ai.Processes);
    }

    [Fact]
    public void V2_1_file_gets_an_ai_card_copied_from_the_game_card_on_the_main_monitor()
    {
        File.WriteAllText(PathJson, """
            { "schemaVersion": 2,
              "appearance": { "corner": "bottomLeft", "fontSizePt": 14, "activeMonitor": "game", "accentColor": "#FF0000" },
              "groups": [ { "id": "cpu", "title": "CPU", "fields": [ { "id": "cputemp", "enabled": false } ] } ] }
            """);
        var s = new SettingsStore(PathJson).Load();
        var ai = s.AiAppearance!;
        Assert.NotSame(s.Appearance, ai);
        Assert.Equal(Corner.BottomLeft, ai.Corner);
        Assert.Equal(14, ai.FontSizePt);
        Assert.Equal("#FF0000", ai.AccentColor);
        Assert.Equal(MonitorChoice.Primary, ai.ActiveMonitor); // no game window to follow
        Assert.Equal(MonitorChoice.Game, s.Appearance.ActiveMonitor);
        Assert.Equal(s.Groups.Select(g => g.Id), s.AiGroups!.Select(g => g.Id));
        Assert.False(s.AiGroups!.First(g => g.Id == "cpu").Fields.First(f => f.Id == F.CpuTemp).Enabled);
        Assert.NotSame(s.Groups[0], s.AiGroups[0]);
    }

    [Fact]
    public void Ai_card_is_saved_apart_from_the_game_card()
    {
        var store = new SettingsStore(PathJson);
        var s = store.Load();
        s.AiAppearance!.Corner = Corner.Center;
        s.AiAppearance.ActiveMonitor = @"\\.\DISPLAY2";
        s.AiAppearance.FontSizePt = 20;
        s.AiGroups!.First(g => g.Id == "gpu").Fields.ForEach(f => f.Enabled = false);
        store.Save(s);

        var r = new SettingsStore(PathJson).Load();
        Assert.Equal(Corner.Center, r.AiAppearance!.Corner);
        Assert.Equal(@"\\.\DISPLAY2", r.AiAppearance.ActiveMonitor);
        Assert.Equal(20, r.AiAppearance.FontSizePt);
        Assert.Equal(Corner.TopRight, r.Appearance.Corner);
        Assert.Equal(11, r.Appearance.FontSizePt);
        Assert.All(r.AiGroups!.First(g => g.Id == "gpu").Fields, f => Assert.False(f.Enabled));
        Assert.Contains(r.Groups.First(g => g.Id == "gpu").Fields, f => f.Enabled);
    }

    [Fact]
    public void ForState_gives_the_ai_card_only_in_ai_mode()
    {
        var s = SettingsStore.Sanitize(new AppSettings());
        Assert.Same(s, s.ForState(FoveaHub.Detection.OverlayState.Active));
        Assert.Same(s, s.ForState(FoveaHub.Detection.OverlayState.Idle));
        var ai = s.ForState(FoveaHub.Detection.OverlayState.Ai);
        Assert.Same(s.AiAppearance, ai.Appearance);
        Assert.Same(s.AiGroups, ai.Groups);
        Assert.Same(s.General, ai.General);
        Assert.Same(ai.Appearance, ai.ForState(FoveaHub.Detection.OverlayState.Ai).Appearance);
    }

    [Fact]
    public void V1_file_gets_the_new_look_but_keeps_position_monitors_and_fields()
    {
        File.WriteAllText(PathJson, """
            { "schemaVersion": 1,
              "appearance": { "corner": "bottomCenter", "offsetX": 40, "offsetY": 7, "fontSizePt": 20, "activeColor": "#00FF00",
                              "showWhenIdle": false, "idleMonitor": "\\\\.\\DISPLAY2", "activeMonitor": "game" },
              "groups": [
                { "id": "fps", "title": "FPS", "fields": [ { "id": "frametime", "enabled": true }, { "id": "fps", "enabled": true }, { "id": "low01", "enabled": true } ] },
                { "id": "gpu", "title": "G", "fields": [ { "id": "vram", "enabled": false }, { "id": "gpuhotspot", "enabled": true, "label": "hs" } ] },
                { "id": "graph", "title": "", "fields": [ { "id": "graph", "enabled": false } ] } ],
              "hotkey": { "modifiers": 1, "key": "F9" } }
            """);
        var s = new SettingsStore(PathJson).Load();
        var a = s.Appearance;
        Assert.Equal(2, s.SchemaVersion);
        Assert.Equal(Corner.BottomCenter, a.Corner);
        Assert.Equal((40, 7), (a.OffsetX, a.OffsetY));
        Assert.False(a.ShowWhenIdle);
        Assert.Equal(@"\\.\DISPLAY2", a.IdleMonitor);
        Assert.Equal(11, a.FontSizePt);              // new look
        Assert.True(a.ShowBackground);
        Assert.Equal("F9", s.Hotkey.Key);

        Assert.Equal(["fps", "graph", "ai", "gpu", "cpu", "vram", "ram", "misc"], s.Groups.Select(g => g.Id));
        var fps = s.Groups.First(g => g.Id == "fps").Fields;
        Assert.Equal([F.Fps, F.Low1, F.Frametime], fps.Take(3).Select(f => f.Id)); // card order
        Assert.True(fps.First(f => f.Id == F.Low01).Enabled);
        Assert.True(fps.First(f => f.Id == F.Low1).Enabled); // card field switched on
        Assert.True(s.Groups.First(g => g.Id == "graph").Fields[0].Enabled);
        Assert.Equal("G", s.Groups.First(g => g.Id == "gpu").Title);
        Assert.Equal("hs", s.Groups.First(g => g.Id == "gpu").Fields.First(f => f.Id == F.GpuHotspot).Label);
        Assert.True(s.Groups.First(g => g.Id == "vram").Fields[0].Enabled);
    }

    [Fact]
    public void Presets_change_the_look_only()
    {
        var a = new AppearanceSettings { Corner = Corner.Center, OffsetX = 99, IdleMonitor = "x", GraphWidthPx = 400 };
        foreach (var id in Presets.All)
        {
            a.ApplyLook(Presets.Get(id));
            Assert.Equal(Corner.Center, a.Corner);
            Assert.Equal(99, a.OffsetX);
            Assert.Equal("x", a.IdleMonitor);
            Assert.Equal(400, a.GraphWidthPx);
        }
        a.ApplyLook(Presets.Get(Presets.Classic));
        Assert.False(a.ShowBackground);
        Assert.Equal("#00FF00", a.ActiveColor);
        a.ApplyLook(Presets.Get(Presets.Compact));
        Assert.Equal(OverlayLayout.SingleLine, a.Layout);
    }
}