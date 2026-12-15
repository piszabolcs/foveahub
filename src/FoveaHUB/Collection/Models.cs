namespace FoveaHub.Collection;

/// <summary>One presented frame of one process, as reported by PresentMon.</summary>
/// <param name="TimestampQpc">CPU start of the frame in QPC ticks (same clock as Stopwatch.GetTimestamp).</param>
/// <param name="MsBetweenPresents">Time since the previous Present of the same swap chain.</param>
/// <param name="MsGpuBusy">GPU busy time of this frame, null when PresentMon reports NA.</param>
public readonly record struct FrameSample(
    int ProcessId,
    string ProcessName,
    long TimestampQpc,
    double MsBetweenPresents,
    double? MsGpuBusy);

/// <summary>Hardware sensor values. Missing sensors are null, never 0.</summary>
public sealed record SensorSnapshot
{
    public string? CpuName { get; init; }
    public double? CpuLoadPct { get; init; }
    public double? CpuMaxCoreLoadPct { get; init; }
    public double? CpuTempC { get; init; }
    public double? CpuPowerW { get; init; }
    public double? CpuClockMhz { get; init; }

    /// <summary>LibreHardwareMonitor identifier of the shown GPU (e.g. "/gpu-nvidia/0"); the key of the GPU choice.</summary>
    public string? GpuId { get; init; }
    public string? GpuName { get; init; }
    public HwKind? GpuKind { get; init; }
    public double? GpuLoadPct { get; init; }
    public double? GpuTempC { get; init; }
    public double? GpuHotspotC { get; init; }
    public double? GpuMemTempC { get; init; }
    public double? GpuPowerW { get; init; }
    public double? GpuClockMhz { get; init; }
    public double? VramUsedMb { get; init; }
    public double? VramTotalMb { get; init; }
    public double? GpuMemClockMhz { get; init; }
    /// <summary>Memory controller (bus) load, NVIDIA only.</summary>
    public double? GpuMemCtrlLoadPct { get; init; }
    public double? GpuFanPct { get; init; }
    public double? PcieRxMBs { get; init; }
    public double? PcieTxMBs { get; init; }

    // NVIDIA through NVML (null on other cards)
    public double? GpuPowerLimitW { get; init; }
    /// <summary>Why the GPU runs below its maximum clock: NVML clocks-event-reason bits, 0 = nothing limits it.</summary>
    public ulong? GpuThrottleReasons { get; init; }
    public int? GpuPState { get; init; }
    /// <summary>Total energy since the driver loaded, in joules.</summary>
    public double? GpuEnergyJ { get; init; }

    /// <summary>Processes on the shown GPU, most video memory first (Windows GPU counters, every vendor).</summary>
    public IReadOnlyList<GpuProcess> GpuProcesses { get; init; } = [];

    public double? RamUsedGb { get; init; }
    public double? RamLoadPct { get; init; }
    public double? RamTotalGb { get; init; }

    public DateTime Timestamp { get; init; } = DateTime.Now;

    public static readonly SensorSnapshot Empty = new();
}
