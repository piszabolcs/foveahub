using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace FoveaHub.Collection;

public enum HwKind { Cpu, Memory, GpuNvidia, GpuAmd, GpuIntel, Other }

/// <summary>One sensor value, copied out of LibreHardwareMonitor so the mapping can be tested without hardware.</summary>
public readonly record struct SensorReading(SensorType Type, string Name, double Value);

/// <summary>One piece of hardware with its sensors (sub-hardware sensors flattened in).</summary>
public sealed record HwReading(string Id, HwKind Kind, string Name, IReadOnlyList<SensorReading> Sensors);

/// <summary>A GPU the user can pick in the settings.</summary>
public sealed record GpuInfo(string Id, string Name, HwKind Kind, bool Integrated);

/// <summary>
/// Turns LibreHardwareMonitor readings into a SensorSnapshot. Sensor names differ per vendor
/// (taken from the LibreHardwareMonitorLib 0.9.6 source); each value lists every known name in order of preference.
/// Missing values stay null, never 0.
/// </summary>
public static partial class SensorMap
{
    public const string AutoGpu = "auto";

    public static SensorSnapshot Build(IReadOnlyList<HwReading> hardware, string? gpuSelection)
    {
        var cpu = hardware.FirstOrDefault(h => h.Kind == HwKind.Cpu);
        var mem = hardware.FirstOrDefault(h => h.Kind == HwKind.Memory && !h.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase));
        var gpu = PickGpu(hardware, gpuSelection);

        double? ramUsed = Find(mem, SensorType.Data, "Memory Used");
        double? ramAvail = Find(mem, SensorType.Data, "Memory Available");
        double? ramLoad = Find(mem, SensorType.Load, "Memory");
        if (ramLoad is null && ramUsed is not null && ramAvail is not null && ramUsed + ramAvail > 0)
            ramLoad = ramUsed / (ramUsed + ramAvail) * 100;

        double? rx = Find(gpu, SensorType.Throughput, "GPU PCIe Rx");
        double? tx = Find(gpu, SensorType.Throughput, "GPU PCIe Tx");

        return new SensorSnapshot
        {
            CpuName = cpu?.Name,
            CpuLoadPct = Find(cpu, SensorType.Load, "CPU Total"),
            CpuMaxCoreLoadPct = Find(cpu, SensorType.Load, "CPU Core Max")
                                ?? Max(cpu, SensorType.Load, n => n.StartsWith("CPU Core #", StringComparison.Ordinal)),
            CpuTempC = CpuTemp(cpu),
            CpuPowerW = Find(cpu, SensorType.Power, "CPU Package", "Package"),
            CpuClockMhz = Find(cpu, SensorType.Clock, "Cores (Average)") ?? Average(cpu, SensorType.Clock, IsCoreClock),

            GpuId = gpu?.Id,
            GpuName = gpu?.Name,
            GpuKind = gpu?.Kind,
            // Intel Arc: "GPU Core" is the global activity; older drivers only give the render/compute engine.
            GpuLoadPct = Find(gpu, SensorType.Load, "GPU Core", "GPU Render/Compute", "D3D 3D"),
            GpuTempC = Find(gpu, SensorType.Temperature, "GPU Core"),
            GpuHotspotC = Find(gpu, SensorType.Temperature, "GPU Hot Spot"),
            GpuMemTempC = Find(gpu, SensorType.Temperature, "GPU Memory Junction", "GPU Memory"),
            // NVIDIA, AMD and Intel Arc: "GPU Package"; AMD RDNA also "GPU PPT"; Intel iGPU "GPU Power"; AMD APU "GPU Core".
            GpuPowerW = Find(gpu, SensorType.Power, "GPU Package", "GPU PPT", "GPU Power", "GPU Total", "GPU Core"),
            GpuClockMhz = Find(gpu, SensorType.Clock, "GPU Core"),
            GpuMemClockMhz = Find(gpu, SensorType.Clock, "GPU Memory"),
            VramUsedMb = Find(gpu, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used"),
            VramTotalMb = Find(gpu, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total"),
            // NVIDIA only: how busy the memory bus is. For LLM decoding this is the real bottleneck.
            GpuMemCtrlLoadPct = Find(gpu, SensorType.Load, "GPU Memory Controller"),
            GpuFanPct = Max(gpu, SensorType.Control, n => n.StartsWith("GPU Fan", StringComparison.Ordinal)),
            PcieRxMBs = rx is { } r ? r / 1048576.0 : null,
            PcieTxMBs = tx is { } t ? t / 1048576.0 : null,

            RamUsedGb = ramUsed,
            RamLoadPct = ramLoad,
            RamTotalGb = ramUsed is not null && ramAvail is not null ? ramUsed + ramAvail : null,
            Timestamp = DateTime.Now,
        };
    }

    public static bool IsGpu(HwKind k) => k is HwKind.GpuNvidia or HwKind.GpuAmd or HwKind.GpuIntel;

    public static IReadOnlyList<GpuInfo> Gpus(IReadOnlyList<HwReading> hardware) =>
        hardware.Where(h => IsGpu(h.Kind)).Select(h => new GpuInfo(h.Id, h.Name, h.Kind, IsIntegrated(h))).ToList();

    /// <summary>The chosen GPU when it is present; otherwise the busiest dedicated GPU, an integrated one only when there is no other.</summary>
    public static HwReading? PickGpu(IReadOnlyList<HwReading> hardware, string? selection)
    {
        var gpus = hardware.Where(h => IsGpu(h.Kind)).ToList();
        if (gpus.Count == 0) return null;
        if (!string.IsNullOrEmpty(selection) && selection != AutoGpu && gpus.FirstOrDefault(g => g.Id == selection) is { } chosen)
            return chosen;
        var dedicated = gpus.Where(g => !IsIntegrated(g)).ToList();
        var pool = dedicated.Count > 0 ? dedicated : gpus;
        // Stable order on ties (all idle): the one with the most VRAM, then the listing order.
        return pool
            .OrderByDescending(g => Find(g, SensorType.Load, "GPU Core") ?? -1)
            .ThenByDescending(g => Find(g, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total") ?? 0)
            .First();
    }

    /// <summary>
    /// False for an integrated GPU that is not shown: a dedicated one is there and the user did not choose the integrated one.
    /// Its last reading is enough for the choice list, and a driver that is not called cannot crash the app.
    /// </summary>
    public static bool NeedsRead(string id, IReadOnlyList<HwReading> last, string? selection)
    {
        if (id == selection || last.FirstOrDefault(h => h.Id == id) is not { } hw) return true;
        return !IsGpu(hw.Kind) || !IsIntegrated(hw) || !last.Any(h => IsGpu(h.Kind) && !IsIntegrated(h));
    }

    public static bool IsIntegrated(HwReading gpu)
    {
        if (gpu.Kind == HwKind.GpuIntel)
            // Intel Arc / Battlemage dedicated cards report their own VRAM; iGPUs only shared D3D memory.
            return Find(gpu, SensorType.SmallData, "GPU Memory Total") is null;
        // AMD APUs: "AMD Radeon(TM) Graphics", "AMD Radeon 780M Graphics", "AMD Radeon 890M".
        return gpu.Kind == HwKind.GpuAmd &&
               (gpu.Name.EndsWith("Graphics", StringComparison.OrdinalIgnoreCase) || ApuName().IsMatch(gpu.Name));
    }

    [GeneratedRegex(@"Radeon\s+\d{3}M\b", RegexOptions.IgnoreCase)]
    private static partial Regex ApuName();

    /// <summary>AMD "Core #3", Intel "CPU Core #3", hybrid Intel "P-Core #1" / "E-Core #2"; never the "(Effective)" variants.</summary>
    [GeneratedRegex(@"^(CPU Core|Core|P-Core|E-Core) #\d+$")]
    private static partial Regex CoreClockName();

    private static bool IsCoreClock(string name) => CoreClockName().IsMatch(name);

    /// <summary>Intel "CPU Package", AMD "Core (Tctl/Tdie)"; otherwise the hottest core or CCD.</summary>
    private static double? CpuTemp(HwReading? cpu) =>
        Find(cpu, SensorType.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core (Tctl)", "Tctl/Tdie", "Core (Tdie)", "Core Max", "CPU Cores")
        ?? Max(cpu, SensorType.Temperature, n => !n.Contains("Distance", StringComparison.Ordinal) &&
                                                (n.StartsWith("Core", StringComparison.Ordinal) || n.StartsWith("CCD", StringComparison.Ordinal) ||
                                                 n.StartsWith("CPU Core", StringComparison.Ordinal) || n.StartsWith("P-Core", StringComparison.Ordinal) ||
                                                 n.StartsWith("E-Core", StringComparison.Ordinal)));

    public static double? Find(HwReading? hw, SensorType type, params string[] names)
    {
        if (hw is null) return null;
        foreach (var name in names)
            foreach (var s in hw.Sensors)
                if (s.Type == type && IsReal(type, s.Value) && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                    return s.Value;
        return null;
    }

    /// <summary>Without the kernel driver (not elevated) LHM reports 0 for temperatures, power and clocks; those are missing, not real.</summary>
    private static bool IsReal(SensorType type, double v) =>
        !double.IsNaN(v) && (v > 0 || type is SensorType.Load or SensorType.Data or SensorType.SmallData or SensorType.Throughput or SensorType.Control);

    private static double? Max(HwReading? hw, SensorType type, Func<string, bool> match)
    {
        if (hw is null) return null;
        double? best = null;
        foreach (var s in hw.Sensors)
            if (s.Type == type && IsReal(type, s.Value) && match(s.Name))
                best = best is null ? s.Value : Math.Max(best.Value, s.Value);
        return best;
    }

    private static double? Average(HwReading? hw, SensorType type, Func<string, bool> match)
    {
        if (hw is null) return null;
        double sum = 0; int n = 0;
        foreach (var s in hw.Sensors)
            if (s.Type == type && !double.IsNaN(s.Value) && s.Value > 0 && match(s.Name)) { sum += s.Value; n++; }
        return n == 0 ? null : sum / n;
    }
}
