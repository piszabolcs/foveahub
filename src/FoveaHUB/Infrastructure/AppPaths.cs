using System.IO;
using System.Reflection;

namespace FoveaHub.Infrastructure;

public static class AppPaths
{
    /// <summary>Overridable for tests.</summary>
    public static string DataDir { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FoveaHUB");

    /// <summary>Empty for the normal instance; a short hash of the data dir when --data-dir is used.</summary>
    public static string InstanceSuffix { get; private set; } = "";

    public static void UseDataDir(string dir)
    {
        DataDir = Path.GetFullPath(dir);
        // string.GetHashCode is randomized per process; FNV-1a is stable, so every process agrees on the name.
        uint h = 2166136261;
        foreach (var ch in DataDir.ToLowerInvariant()) { h ^= ch; h *= 16777619; }
        InstanceSuffix = "." + h.ToString("x8");
    }

    public static string MutexName => @"Local\FoveaHUB.SingleInstance.psz" + InstanceSuffix;

    /// <summary>Whether an instance with this data dir is running (this process included).</summary>
    public static bool InstanceRunning()
    {
        try
        {
            if (!Mutex.TryOpenExisting(MutexName, out var m)) return false;
            m.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true; // exists, owned by the elevated instance
        }
    }

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string SessionsDir => Path.Combine(DataDir, "sessions");

    public static string AppDir => AppContext.BaseDirectory;
    public static string PresentMonExe => Path.Combine(AppDir, "tools", "PresentMon.exe");
    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppDir, "FoveaHUB.exe");

    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }
}
