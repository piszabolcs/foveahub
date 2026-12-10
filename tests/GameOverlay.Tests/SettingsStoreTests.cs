using System.IO;
using GameOverlay.Settings;

namespace GameOverlay.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameOverlayTests_" + Guid.NewGuid().ToString("N"));
    private string PathJson => Path.Combine(_dir, "settings.json");

    public SettingsStoreTests()
    {
        Directory.CreateDirectory(_dir);
        GameOverlay.Infrastructure.AppPaths.DataDir = _dir; // keep the log out of the real %APPDATA%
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
        Assert.Equal(12, s.Appearance.FontSizePt);
        Assert.Equal("#00FF00", s.Appearance.ActiveColor);
        Assert.Equal(7, s.Groups.SelectMany(g => g.Fields).Count(f => f.Enabled));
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
        Assert.Equal("graph", r.Groups[0].Id);
        var rg = r.Groups.First(g => g.Id == "gpu");
        Assert.Equal(F.Vram, rg.Fields[0].Id);
        Assert.Equal("VR", rg.Fields[0].Label);
        Assert.Equal("#123456", rg.Fields[0].Color);
    }

    [Fact]
    public void Corrupt_file_is_kept_aside_and_defaults_load()
    {
        File.WriteAllText(PathJson, "{ this is not json");
        var s = new SettingsStore(PathJson).Load();
        Assert.True(File.Exists(Path.Combine(_dir, "settings.bad.json")));
        Assert.Equal(12, s.Appearance.FontSizePt);
    }

    [Fact]
    public void Out_of_range_values_are_clamped_and_unknown_fields_dropped()
    {
        File.WriteAllText(PathJson, """
            { "schemaVersion": 1,
              "appearance": { "fontSizePt": 500, "outlineWidthPx": -3 },
              "groups": [ { "id": "fps", "title": "X", "fields": [ { "id": "nope", "enabled": true }, { "id": "fps", "enabled": false } ] } ] }
            """);
        var s = new SettingsStore(PathJson).Load();
        Assert.Equal(72, s.Appearance.FontSizePt);
        Assert.Equal(0, s.Appearance.OutlineWidthPx);
        var fps = s.Groups.First(g => g.Id == "fps");
        Assert.Equal("X", fps.Title);
        Assert.DoesNotContain(fps.Fields, f => f.Id == "nope");
        Assert.False(fps.Fields.First(f => f.Id == F.Fps).Enabled);
        Assert.Equal(FieldCatalog.Groups.Count, s.Groups.Count); // missing groups appended
        Assert.Equal(FieldCatalog.Fields.Count, s.Groups.Sum(g => g.Fields.Count));
    }
}
