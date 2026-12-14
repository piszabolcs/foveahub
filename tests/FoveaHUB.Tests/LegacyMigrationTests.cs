using System.IO;
using FoveaHub.Infrastructure;

namespace FoveaHub.Tests;

public sealed class LegacyMigrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FoveaHUBTests_" + Guid.NewGuid().ToString("N"));
    private string Old => Path.Combine(_root, "GameOverlay");
    private string New => Path.Combine(_root, "FoveaHUB");

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* ignore */ }
    }

    [Fact]
    public void CopiesSettingsAndSessionsButNotLogs()
    {
        Directory.CreateDirectory(Path.Combine(Old, "sessions"));
        File.WriteAllText(Path.Combine(Old, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(Old, "log.txt"), "x");
        File.WriteAllText(Path.Combine(Old, "sessions", "a.csv"), "y");

        Assert.True(LegacyMigration.MigrateData(Old, New));

        Assert.True(File.Exists(Path.Combine(New, "settings.json")));
        Assert.True(File.Exists(Path.Combine(New, "sessions", "a.csv")));
        Assert.False(File.Exists(Path.Combine(New, "log.txt")));
        Assert.True(File.Exists(Path.Combine(Old, "settings.json"))); // copy, the old folder stays
        Assert.False(Directory.Exists(New + ".migrating"));
    }

    [Fact]
    public void DoesNothingWhenNewFolderExists()
    {
        Directory.CreateDirectory(Old);
        File.WriteAllText(Path.Combine(Old, "settings.json"), "old");
        Directory.CreateDirectory(New);
        File.WriteAllText(Path.Combine(New, "settings.json"), "new");

        Assert.False(LegacyMigration.MigrateData(Old, New));
        Assert.Equal("new", File.ReadAllText(Path.Combine(New, "settings.json")));
    }

    [Fact]
    public void DoesNothingWithoutLegacyFolder() => Assert.False(LegacyMigration.MigrateData(Old, New));
}
