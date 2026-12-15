using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using FoveaHub.Infrastructure;

namespace FoveaHub.Collection;

/// <summary>One process on the GPU: its dedicated video memory and engine load (Task Manager's numbers).</summary>
public sealed record GpuProcess(int Pid, string Name, double DedicatedMb, double LoadPct);

/// <summary>Per-process and per-adapter GPU use on one adapter, from the Windows GPU performance counters.</summary>
public sealed record GpuUsage(IReadOnlyList<GpuProcess> Processes, double? AdapterLoadPct, double? AdapterDedicatedMb)
{
    public static readonly GpuUsage Empty = new([], null, null);
}

/// <summary>
/// Windows "GPU Engine", "GPU Process Memory" and "GPU Adapter Memory" counters (PDH). They work for every vendor and,
/// unlike NVML under WDDM, give the video memory of each process. Sampled once per second; the first sample has no load yet.
/// </summary>
public sealed partial class GpuCounters : IDisposable
{
    private IntPtr _query, _engine, _procMem, _adapterMem;
    private bool _tried, _ok;
    private readonly Dictionary<int, string> _names = [];

    /// <param name="vramUsedMb">VRAM in use on the shown GPU, to find its adapter among several (the closest dedicated usage).</param>
    public GpuUsage Sample(double? vramUsedMb)
    {
        if (!Init()) return GpuUsage.Empty;
        if (PdhCollectQueryData(_query) != 0) return GpuUsage.Empty;

        var engines = Read(_engine);
        var procMem = Read(_procMem);
        var adapters = Read(_adapterMem);
        var adapterMb = new Dictionary<string, double>();
        foreach (var (inst, v) in adapters)
            if (Luid(inst) is { } l) adapterMb[l] = adapterMb.GetValueOrDefault(l) + v / 1048576.0;
        if (adapterMb.Count == 0) return GpuUsage.Empty;

        var luid = adapterMb
            .OrderBy(kv => vramUsedMb is { } u ? Math.Abs(kv.Value - u) : -kv.Value)
            .First().Key;
        return Build(luid, adapterMb[luid], engines, procMem, Name);
    }

    /// <summary>Pure part, testable: counter instance names and values → usage of one adapter.</summary>
    public static GpuUsage Build(string luid, double adapterMb, IEnumerable<(string Instance, double Value)> engines,
        IEnumerable<(string Instance, double Value)> procMem, Func<int, string> nameOf)
    {
        // Load per process = busiest engine type (sum over engines of that type), like Task Manager.
        var perProcType = new Dictionary<(int Pid, string Type), double>();
        var perAdapterType = new Dictionary<string, double>();
        foreach (var (inst, v) in engines)
        {
            var m = EngineName().Match(inst);
            if (!m.Success || m.Groups["luid"].Value != luid) continue;
            int pid = int.Parse(m.Groups["pid"].Value);
            var type = m.Groups["type"].Value;
            perProcType[(pid, type)] = perProcType.GetValueOrDefault((pid, type)) + v;
            perAdapterType[type] = perAdapterType.GetValueOrDefault(type) + v;
        }
        var load = perProcType.GroupBy(kv => kv.Key.Pid).ToDictionary(g => g.Key, g => g.Max(kv => kv.Value));

        var mem = new Dictionary<int, double>();
        foreach (var (inst, v) in procMem)
        {
            var m = ProcMemName().Match(inst);
            if (!m.Success || m.Groups["luid"].Value != luid) continue;
            int pid = int.Parse(m.Groups["pid"].Value);
            mem[pid] = mem.GetValueOrDefault(pid) + v / 1048576.0;
        }

        // The desktop compositor (and csrss) report other processes' shared surfaces as their own, often more than the
        // whole card holds; they are left out, and no process can hold more than the adapter.
        var list = mem.Keys.Union(load.Keys)
            .Where(pid => pid > 0)
            .Select(pid => new GpuProcess(pid, nameOf(pid), Math.Min(mem.GetValueOrDefault(pid), adapterMb), Math.Min(100, load.GetValueOrDefault(pid))))
            .Where(p => !SystemProcesses.Contains(p.Name))
            .Where(p => p.DedicatedMb >= 1 || p.LoadPct >= 1)
            .OrderByDescending(p => p.DedicatedMb)
            .ToList();
        double? adapterLoad = perAdapterType.Count > 0 ? Math.Min(100, perAdapterType.Values.Max()) : null;
        return new GpuUsage(list, adapterLoad, adapterMb);
    }

    private static readonly HashSet<string> SystemProcesses = new(StringComparer.OrdinalIgnoreCase) { "dwm.exe", "csrss.exe" };

    [GeneratedRegex(@"^pid_(?<pid>\d+)_luid_(?<luid>0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+)_phys_\d+_eng_\d+_engtype_(?<type>.+)$")]
    private static partial Regex EngineName();

    [GeneratedRegex(@"^pid_(?<pid>\d+)_luid_(?<luid>0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+)_phys_\d+$")]
    private static partial Regex ProcMemName();

    [GeneratedRegex(@"luid_(?<luid>0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+)_phys")]
    private static partial Regex LuidPart();

    private static string? Luid(string instance) => LuidPart().Match(instance) is { Success: true } m ? m.Groups["luid"].Value : null;

    private string Name(int pid)
    {
        if (_names.TryGetValue(pid, out var n)) return n;
        try { using var p = Process.GetProcessById(pid); n = p.ProcessName + ".exe"; }
        catch { n = $"pid {pid}"; }
        if (_names.Count > 2000) _names.Clear();
        return _names[pid] = n;
    }

    private bool Init()
    {
        if (_tried) return _ok;
        _tried = true;
        try
        {
            _ok = PdhOpenQuery(null, IntPtr.Zero, out _query) == 0
                  && PdhAddEnglishCounter(_query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _engine) == 0
                  && PdhAddEnglishCounter(_query, @"\GPU Process Memory(*)\Dedicated Usage", IntPtr.Zero, out _procMem) == 0
                  && PdhAddEnglishCounter(_query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out _adapterMem) == 0;
            if (!_ok) Log.Info("GPU performance counters not available");
        }
        catch (Exception ex)
        {
            Log.Error("GPU performance counters failed", ex);
            _ok = false;
        }
        return _ok;
    }

    private static List<(string, double)> Read(IntPtr counter)
    {
        var result = new List<(string, double)>();
        uint size = 0;
        int rc = PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out _, IntPtr.Zero);
        if (rc != PDH_MORE_DATA || size == 0) return result;
        var buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out var count, buf) != 0) return result;
            int stride = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(buf + i * stride);
                if (item.CStatus is 0 or 1 && item.Name != IntPtr.Zero && !double.IsNaN(item.Value))
                    result.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value));
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
        return result;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
        _ok = false;
    }

    private const uint PDH_FMT_DOUBLE = 0x00000200, PDH_FMT_NOCAP100 = 0x00008000;
    private const int PDH_MORE_DATA = unchecked((int)0x800007D2);

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE_ITEM
    {
        public IntPtr Name;
        public uint CStatus;
        public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhOpenQuery(string? source, IntPtr userData, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr buffer);
    [DllImport("pdh.dll")] private static extern int PdhCloseQuery(IntPtr query);
}
