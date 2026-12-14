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
    public double? CpuLoadPct { get; init; }
    public double? CpuMaxCoreLoadPct { get; init; }
    public double? CpuTempC { get; init; }
    public double? CpuPowerW { get; init; }
    public double? CpuClockMhz { get; init; }

    public string? GpuName { get; init; }
    public double? GpuLoadPct { get; init; }
    public double? GpuTempC { get; init; }
    public double? GpuHotspotC { get; init; }
    public double? GpuMemTempC { get; init; }
    public double? GpuPowerW { get; init; }
    public double? GpuClockMhz { get; init; }
    public double? VramUsedMb { get; init; }
    public double? VramTotalMb { get; init; }

    public double? RamUsedGb { get; init; }
    public double? RamLoadPct { get; init; }
    public double? RamTotalGb { get; init; }

    public DateTime Timestamp { get; init; } = DateTime.Now;

    public static readonly SensorSnapshot Empty = new();
}
