using System.IO;
using GameOverlay.Overlay;
using GameOverlay.Settings;

namespace GameOverlay.Tests;

public class PlacementTests
{
    // Work area of a second monitor left of the primary: x -2560..0, y 431..1871 (minus a 48 px taskbar).
    private const int L = -2560, T = 431, W = 2560, H = 1392;
    private const int Ow = 200, Oh = 100, Off = 12;

    [Theory]
    [InlineData(Corner.TopLeft, L + Off, T + Off)]
    [InlineData(Corner.TopCenter, L + (W - Ow) / 2, T + Off)]
    [InlineData(Corner.TopRight, L + W - Ow - Off, T + Off)]
    [InlineData(Corner.MiddleLeft, L + Off, T + (H - Oh) / 2)]
    [InlineData(Corner.Center, L + (W - Ow) / 2, T + (H - Oh) / 2)]
    [InlineData(Corner.MiddleRight, L + W - Ow - Off, T + (H - Oh) / 2)]
    [InlineData(Corner.BottomLeft, L + Off, T + H - Oh - Off)]
    [InlineData(Corner.BottomCenter, L + (W - Ow) / 2, T + H - Oh - Off)]
    [InlineData(Corner.BottomRight, L + W - Ow - Off, T + H - Oh - Off)]
    public void Nine_positions(Corner c, int x, int y)
    {
        Assert.Equal((x, y), OverlayPlacement.Compute(L, T, W, H, Ow, Oh, c, Off, Off));
    }

    [Fact]
    public void Cell_round_trips()
    {
        foreach (var c in Enum.GetValues<Corner>())
        {
            var (col, row) = OverlayPlacement.Cell(c);
            Assert.Equal(c, OverlayPlacement.FromCell(col, row));
        }
    }
}

public sealed class SettingsMigrationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameOverlayTests_" + Guid.NewGuid().ToString("N"));

    public SettingsMigrationTests()
    {
        Directory.CreateDirectory(_dir);
        GameOverlay.Infrastructure.AppPaths.DataDir = _dir;
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void V1_0_file_keeps_its_corner_and_gets_monitor_defaults()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """{ "schemaVersion": 1, "appearance": { "corner": "bottomRight", "showWhenIdle": true } }""");
        var s = new SettingsStore(path).Load();
        Assert.Equal(Corner.BottomRight, s.Appearance.Corner);
        Assert.Equal(MonitorChoice.Game, s.Appearance.ActiveMonitor);
        Assert.Equal(MonitorChoice.Primary, s.Appearance.IdleMonitor);
    }

    [Fact]
    public void New_position_and_monitors_round_trip()
    {
        var path = Path.Combine(_dir, "settings.json");
        var store = new SettingsStore(path);
        var s = store.Load();
        s.Appearance.Corner = Corner.MiddleRight;
        s.Appearance.ActiveMonitor = @"\\.\DISPLAY2";
        s.Appearance.IdleMonitor = @"\\.\DISPLAY2";
        s.Appearance.ShowWhenIdle = false;
        store.Save(s);

        var r = new SettingsStore(path).Load();
        Assert.Equal(Corner.MiddleRight, r.Appearance.Corner);
        Assert.Equal(@"\\.\DISPLAY2", r.Appearance.ActiveMonitor);
        Assert.Equal(@"\\.\DISPLAY2", r.Appearance.IdleMonitor);
        Assert.False(r.Appearance.ShowWhenIdle);
    }
}
