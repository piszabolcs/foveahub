using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using FoveaHub.Infrastructure;

namespace FoveaHub.Collection;

/// <summary>
/// Stops ETW sessions left behind by PresentMon processes that were killed instead of stopped (GameOverlay*, FoveaHUB*).
/// Windows lets one provider feed at most 8 sessions; with the graphics kernel provider held by leftovers, a new
/// PresentMon session starts fine but receives no frames at all. Needs administrator rights (the app normally has them).
/// </summary>
public static partial class EtwSessions
{
    [GeneratedRegex(@"^(GameOverlay|FoveaHUB)(\.[0-9A-Za-z]+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex OursRegex();

    /// <summary>Our session names in "logman query -ets" output, except <paramref name="own"/>.</summary>
    public static List<string> Leftovers(string logmanOutput, string own)
    {
        var result = new List<string>();
        foreach (var raw in logmanOutput.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var m = Regex.Match(line, @"^(\S+)\s+Trace\s+\S+\s*$");
            if (!m.Success) continue;
            var name = m.Groups[1].Value;
            if (OursRegex().IsMatch(name) && !string.Equals(name, own, StringComparison.OrdinalIgnoreCase)) result.Add(name);
        }
        return result;
    }

    public static void StopLeftovers(string own)
    {
        try
        {
            var stopped = new List<string>();
            foreach (var name in Leftovers(Run("query -ets"), own))
                if (RunExit($"stop \"{name}\" -ets") == 0) stopped.Add(name);
            if (stopped.Count > 0) Log.Info($"Stopped leftover ETW sessions: {string.Join(", ", stopped)}");
        }
        catch (Exception ex)
        {
            Log.Error("Could not clean up leftover ETW sessions", ex);
        }
    }

    public static void Stop(string name)
    {
        try { RunExit($"stop \"{name}\" -ets"); } catch { /* best effort */ }
    }

    private static string Logman => Path.Combine(Environment.SystemDirectory, "logman.exe");

    private static string Run(string args)
    {
        using var p = Process.Start(new ProcessStartInfo(Logman, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(10_000);
        return output;
    }

    private static int RunExit(string args)
    {
        using var p = Process.Start(new ProcessStartInfo(Logman, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        p.StandardOutput.ReadToEnd();
        return p.WaitForExit(10_000) ? p.ExitCode : -1;
    }
}
