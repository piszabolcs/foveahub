using System.IO;
using System.Text;

namespace GameOverlay.Infrastructure;

/// <summary>Rolling error/state log: log.txt, max 1 MB, 3 files (log.txt, log.1.txt, log.2.txt).</summary>
public static class Log
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();

    public static string FilePath => Path.Combine(AppPaths.DataDir, "log.txt");

    public static void Info(string message) => Write("INFO", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > MaxBytes) Roll();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }

    private static void Roll()
    {
        var p2 = Path.Combine(AppPaths.DataDir, "log.2.txt");
        var p1 = Path.Combine(AppPaths.DataDir, "log.1.txt");
        if (File.Exists(p2)) File.Delete(p2);
        if (File.Exists(p1)) File.Move(p1, p2);
        File.Move(FilePath, p1);
    }
}
