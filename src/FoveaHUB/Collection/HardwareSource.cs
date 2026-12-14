using System.Text;
using FoveaHub.Infrastructure;
using LibreHardwareMonitor.Hardware;

namespace FoveaHub.Collection;

/// <summary>Reads CPU, GPU and RAM sensors through LibreHardwareMonitorLib once per second.</summary>
public sealed class HardwareSource : IDisposable
{
    private readonly Computer _computer;
    private readonly object _gate = new();
    private Timer? _timer;
    private volatile SensorSnapshot _latest = SensorSnapshot.Empty;
    private bool _opened;

    public SensorSnapshot Latest => _latest;
    public event Action<SensorSnapshot>? Updated;

    public HardwareSource()
    {
        _computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true };
    }

    public void Start(int intervalMs = 1000)
    {
        _timer = new Timer(_ => Tick(), null, 0, intervalMs);
    }

    private void Tick()
    {
        if (!Monitor.TryEnter(_gate)) return; // previous read still running
        try
        {
            if (!_opened)
            {
                _computer.Open();
                _opened = true;
            }
            var snap = Read();
            _latest = snap;
            Updated?.Invoke(snap);
        }
        catch (Exception ex)
        {
            Log.Error("Sensor read failed", ex);
        }
        finally { Monitor.Exit(_gate); }
    }

    private SensorSnapshot Read()
    {
        IHardware? cpu = null, mem = null;
        var gpus = new List<IHardware>();
        foreach (var hw in _computer.Hardware)
        {
            hw.Update();
            foreach (var sub in hw.SubHardware) sub.Update();
            switch (hw.HardwareType)
            {
                case HardwareType.Cpu: cpu ??= hw; break;
                case HardwareType.Memory when !hw.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase): mem ??= hw; break;
                case HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel: gpus.Add(hw); break;
            }
        }

        var gpu = PickGpu(gpus);

        double? ramUsed = Find(mem, SensorType.Data, "Memory Used");
        double? ramAvail = Find(mem, SensorType.Data, "Memory Available");
        double? ramLoad = Find(mem, SensorType.Load, "Memory");
        if (ramLoad is null && ramUsed is not null && ramAvail is not null && ramUsed + ramAvail > 0)
            ramLoad = ramUsed / (ramUsed + ramAvail) * 100;

        return new SensorSnapshot
        {
            CpuLoadPct = Find(cpu, SensorType.Load, "CPU Total"),
            CpuMaxCoreLoadPct = Find(cpu, SensorType.Load, "CPU Core Max") ?? Max(cpu, SensorType.Load, n => n.StartsWith("CPU Core #", StringComparison.Ordinal)),
            CpuTempC = CpuTemp(cpu),
            CpuPowerW = Find(cpu, SensorType.Power, "Package", "CPU Package"),
            CpuClockMhz = Find(cpu, SensorType.Clock, "Cores (Average)") ?? Average(cpu, SensorType.Clock, n => n.StartsWith("Core #", StringComparison.Ordinal) && !n.Contains("Effective")),

            GpuName = gpu?.Name,
            GpuLoadPct = Find(gpu, SensorType.Load, "GPU Core"),
            GpuTempC = Find(gpu, SensorType.Temperature, "GPU Core"),
            GpuHotspotC = Find(gpu, SensorType.Temperature, "GPU Hot Spot"),
            GpuMemTempC = Find(gpu, SensorType.Temperature, "GPU Memory Junction", "GPU Memory"),
            GpuPowerW = Find(gpu, SensorType.Power, "GPU Package", "GPU Power", "GPU Core"),
            GpuClockMhz = Find(gpu, SensorType.Clock, "GPU Core"),
            VramUsedMb = Find(gpu, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used"),
            VramTotalMb = Find(gpu, SensorType.SmallData, "GPU Memory Total"),

            RamUsedGb = ramUsed,
            RamLoadPct = ramLoad,
            RamTotalGb = ramUsed is not null && ramAvail is not null ? ramUsed + ramAvail : null,
            Timestamp = DateTime.Now,
        };
    }

    /// <summary>Highest-load dedicated GPU; an integrated GPU only when there is no other.</summary>
    private static IHardware? PickGpu(List<IHardware> gpus)
    {
        if (gpus.Count == 0) return null;
        var dedicated = gpus.Where(g => !IsIntegrated(g)).ToList();
        var pool = dedicated.Count > 0 ? dedicated : gpus;
        return pool.OrderByDescending(g => Find(g, SensorType.Load, "GPU Core") ?? -1).First();
    }

    private static bool IsIntegrated(IHardware gpu)
    {
        if (gpu.HardwareType == HardwareType.GpuIntel) return true;
        // AMD APUs report names like "AMD Radeon(TM) Graphics" or "AMD Radeon 780M Graphics".
        return gpu.HardwareType == HardwareType.GpuAmd && gpu.Name.EndsWith("Graphics", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"CPU Package" (Intel) or "Core (Tctl/Tdie)" (AMD); otherwise the hottest core.</summary>
    private static double? CpuTemp(IHardware? cpu) =>
        Find(cpu, SensorType.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core (Tctl)", "Tctl/Tdie")
        ?? Max(cpu, SensorType.Temperature, n => n.StartsWith("Core", StringComparison.Ordinal) || n.StartsWith("CCD", StringComparison.Ordinal));

    private static IEnumerable<ISensor> Sensors(IHardware hw) => hw.Sensors.Concat(hw.SubHardware.SelectMany(s => s.Sensors));

    private static double? Find(IHardware? hw, SensorType type, params string[] names)
    {
        if (hw is null) return null;
        foreach (var name in names)
            foreach (var s in Sensors(hw))
                if (s.SensorType == type && s.Value is { } v && IsReal(type, v) && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                    return v;
        return null;
    }

    /// <summary>Without the kernel driver (not elevated) LHM reports 0 for temperatures, power and clocks; those are missing, not real.</summary>
    private static bool IsReal(SensorType type, float v) =>
        !float.IsNaN(v) && (v > 0 || type is SensorType.Load or SensorType.Data or SensorType.SmallData);

    private static double? Max(IHardware? hw, SensorType type, Func<string, bool> match)
    {
        if (hw is null) return null;
        double? best = null;
        foreach (var s in Sensors(hw))
            if (s.SensorType == type && s.Value is { } v && !float.IsNaN(v) && v > 0 && match(s.Name))
                best = best is null ? v : Math.Max(best.Value, v);
        return best;
    }

    private static double? Average(IHardware? hw, SensorType type, Func<string, bool> match)
    {
        if (hw is null) return null;
        double sum = 0; int n = 0;
        foreach (var s in Sensors(hw))
            if (s.SensorType == type && s.Value is { } v && !float.IsNaN(v) && v > 0 && match(s.Name)) { sum += v; n++; }
        return n == 0 ? null : sum / n;
    }

    /// <summary>Text dump of every sensor, for diagnostics (--dump-sensors).</summary>
    public string Dump()
    {
        lock (_gate)
        {
            if (!_opened) { _computer.Open(); _opened = true; }
            var sb = new StringBuilder();
            foreach (var hw in _computer.Hardware)
            {
                hw.Update();
                foreach (var sub in hw.SubHardware) sub.Update();
                sb.AppendLine($"[{hw.HardwareType}] {hw.Name}");
                foreach (var s in Sensors(hw))
                    sb.AppendLine($"   {s.SensorType,-12} {s.Name,-32} {s.Value?.ToString("0.##") ?? "null"}");
            }
            return sb.ToString();
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        lock (_gate)
        {
            if (_opened) _computer.Close();
            _opened = false;
        }
    }
}
