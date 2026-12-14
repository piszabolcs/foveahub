using System.IO;
using FoveaHub.Startup;

namespace FoveaHub.Infrastructure;

/// <summary>
/// Moves a GameOverlay (v1.x) install over to FoveaHUB: copies %APPDATA%\GameOverlay to %APPDATA%\FoveaHUB
/// once, and removes the old "GameOverlay" scheduled task so the old exe is never started again.
/// The old data folder is left in place (copy, not move), so nothing is lost if the copy is interrupted.
/// </summary>
public static class LegacyMigration
{
    public const string LegacyName = "GameOverlay";

    public static string LegacyDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyName);

    /// <summary>Copies the legacy data folder when the new one does not exist yet. Returns true when it copied.</summary>
    public static bool MigrateData(string legacyDir, string newDir)
    {
        try
        {
            if (Directory.Exists(newDir) || !Directory.Exists(legacyDir)) return false;
            // Copy into a temp folder first, then rename: a half-finished copy never looks like a finished one.
            var tmp = newDir + ".migrating";
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            CopyDir(legacyDir, tmp);
            Directory.Move(tmp, newDir);
            Log.Info($"Migrated data from {legacyDir}.");
            return true;
        }
        catch
        {
            // No Log here: writing the log would create the new folder and stop the retry at the next start.
            return false;
        }
    }

    private static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from))
        {
            var name = Path.GetFileName(f);
            if (name.StartsWith("log", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                continue; // old diagnostics log, not worth carrying over
            File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        }
        foreach (var d in Directory.GetDirectories(from))
            CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    /// <summary>Deletes the v1.x scheduled task. Needs elevation; a missing task is fine.</summary>
    public static void RemoveLegacyTask()
    {
        if (!Elevation.IsElevated || !TaskSchedulerService.Exists(LegacyName)) return;
        if (TaskSchedulerService.Delete(LegacyName)) Log.Info("Removed the old GameOverlay scheduled task.");
    }
}
