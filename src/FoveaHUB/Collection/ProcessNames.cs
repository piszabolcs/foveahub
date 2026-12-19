using System.Collections.Concurrent;
using System.Diagnostics;

namespace FoveaHub.Collection;

/// <summary>
/// "name.exe" of a pid, cached. Works for protected processes too (anti-cheat games), because the name comes from the
/// system process list and needs no handle to the process.
/// </summary>
public static class ProcessNames
{
    private static readonly ConcurrentDictionary<int, (string? Name, long At)> Cache = new();
    private const long TtlMs = 30_000; // pids are reused, so names expire

    public static string? Of(int pid)
    {
        var now = Environment.TickCount64;
        if (Cache.TryGetValue(pid, out var e) && now - e.At < TtlMs) return e.Name;
        string? name = null;
        try
        {
            using var p = Process.GetProcessById(pid);
            name = p.ProcessName + ".exe";
        }
        catch { /* exited or never existed */ }
        Cache[pid] = (name, now);
        return name;
    }
}
