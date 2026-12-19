using System.Text;
using FoveaHub.Infrastructure;
using LibreHardwareMonitor.Hardware;

namespace FoveaHub.Collection;

/// <summary>
/// Reads CPU, GPU and RAM sensors through LibreHardwareMonitorLib once per second (NVIDIA, AMD and Intel),
/// maps them with <see cref="SensorMap"/> and adds the NVML extras on NVIDIA cards.
/// </summary>
public sealed class HardwareSource : IDisposable
{
    private readonly Computer _computer;
    private readonly object _gate = new();
    private Timer? _timer;
    private volatile SensorSnapshot _latest = SensorSnapshot.Empty;
    private bool _opened;
    private IReadOnlyList<HwReading> _last = [];

    private readonly NvmlSource _nvml = new();
    private readonly GpuCounters _counters = new();

    public SensorSnapshot Latest => _latest;
    public event Action<SensorSnapshot>? Updated;

    /// <summary>"auto" or a GPU identifier from <see cref="Gpus"/>; read on every tick.</summary>
    public volatile string GpuSelection = SensorMap.AutoGpu;

    /// <summary>Every GPU found on the last read, for the settings choice.</summary>
    public IReadOnlyList<GpuInfo> Gpus { get; private set; } = [];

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
        var readings = new List<HwReading>();
        foreach (var hw in _computer.Hardware)
        {
            var id = hw.Identifier.ToString();
            if (!SensorMap.NeedsRead(id, _last, GpuSelection))
            {
                readings.Add(_last.First(h => h.Id == id));
                continue;
            }
            hw.Update();
            foreach (var sub in hw.SubHardware) sub.Update();
            var values = Sensors(hw)
                .Where(s => s.Value is not null)
                .Select(s => new SensorReading(s.SensorType, s.Name, s.Value!.Value))
                .ToList();
            readings.Add(new HwReading(id, Kind(hw.HardwareType), hw.Name, values));
        }

        _last = readings;
        Gpus = SensorMap.Gpus(readings);
        var snap = SensorMap.Build(readings, GpuSelection);
        if (snap.GpuKind == HwKind.GpuNvidia && snap.GpuName is { } name) snap = _nvml.Enrich(snap, name);

        // Windows counters: who uses the GPU, and a fallback for cards LibreHardwareMonitor does not read.
        var usage = _counters.Sample(snap.VramUsedMb);
        snap = snap with
        {
            GpuProcesses = usage.Processes,
            GpuLoadPct = snap.GpuLoadPct ?? usage.AdapterLoadPct,
            VramUsedMb = snap.VramUsedMb ?? usage.AdapterDedicatedMb,
        };
        return snap;
    }

    private static HwKind Kind(HardwareType t) => t switch
    {
        HardwareType.Cpu => HwKind.Cpu,
        HardwareType.Memory => HwKind.Memory,
        HardwareType.GpuNvidia => HwKind.GpuNvidia,
        HardwareType.GpuAmd => HwKind.GpuAmd,
        HardwareType.GpuIntel => HwKind.GpuIntel,
        _ => HwKind.Other,
    };

    private static IEnumerable<ISensor> Sensors(IHardware hw) => hw.Sensors.Concat(hw.SubHardware.SelectMany(s => s.Sensors));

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
            _nvml.Dispose();
            _counters.Dispose();
        }
    }
}
