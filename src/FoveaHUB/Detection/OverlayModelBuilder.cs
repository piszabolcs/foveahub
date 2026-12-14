using System.Globalization;
using FoveaHub.Collection;
using FoveaHub.Settings;

namespace FoveaHub.Detection;

public sealed record OverlayModel
{
    public OverlayState State { get; init; }
    public string? GameName { get; init; }
    public int? GamePid { get; init; }
    /// <summary>Formatted value per field id; "--" for missing data. Only fields that make sense in the state are present.</summary>
    public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();
    public double[] Frametimes { get; init; } = [];
    /// <summary>Shown instead of the FPS values, e.g. "FPS: nincs jog".</summary>
    public string? FpsNotice { get; init; }
    public SensorSnapshot Sensors { get; init; } = SensorSnapshot.Empty;
    public FrameStats? Stats { get; init; }
}

/// <summary>Builds the 4 Hz OverlayModel: rounding and formatting only, no state.</summary>
public static class OverlayModelBuilder
{
    public const string Missing = "--";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static OverlayModel Build(OverlayState state, string? gameName, int? gamePid, FrameStats? stats,
        long sessionStartFrames, double sessionStartMs, TimeSpan sessionTime, SensorSnapshot s,
        FrameSourceStatus sourceStatus, GeneralSettings general, DateTime now)
    {
        var v = new Dictionary<string, string>();
        bool active = state == OverlayState.Active;

        if (active)
        {
            v[F.Fps] = N0(stats?.Fps);
            v[F.Frametime] = Ms(stats?.FrametimeMs);
            v[F.Low1] = N0(stats?.Low1Fps);
            v[F.Low01] = N0(stats?.Low01Fps);
            v[F.P99] = Ms(stats?.P99FrametimeMs);
            double? avg = null;
            if (stats is not null)
            {
                var frames = stats.TotalFrames - sessionStartFrames;
                var ms = stats.TotalMs - sessionStartMs;
                if (frames > 0 && ms > 0) avg = frames / (ms / 1000.0);
            }
            v[F.AvgFps] = N0(avg);
            v[F.GameName] = gameName is null ? Missing : StripExe(gameName);
            v[F.SessionTime] = sessionTime.TotalHours >= 1
                ? $"{(int)sessionTime.TotalHours}:{sessionTime.Minutes:00}:{sessionTime.Seconds:00}"
                : $"{sessionTime.Minutes}:{sessionTime.Seconds:00}";
        }

        v[F.GpuLoad] = Pct(s.GpuLoadPct);
        v[F.GpuTemp] = Temp(s.GpuTempC);
        v[F.GpuHotspot] = Temp(s.GpuHotspotC);
        v[F.GpuMemTemp] = Temp(s.GpuMemTempC);
        v[F.GpuClock] = s.GpuClockMhz is { } gc ? $"{gc.ToString("0", Inv)} MHz" : Missing;
        v[F.GpuPower] = Watt(s.GpuPowerW);
        v[F.Vram] = s.VramUsedMb is { } vr
            ? general.MemoryUnit == "MB" ? $"{vr.ToString("0", Inv)} MB" : $"{(vr / 1024).ToString("0.0", Inv)} GB"
            : Missing;
        if (s.VramTotalMb is { } vt && s.VramUsedMb is not null)
            v[F.VramTotal] = general.MemoryUnit == "MB" ? $"{vt.ToString("0", Inv)} MB" : $"{(vt / 1024).ToString("0.0", Inv)} GB";

        v[F.CpuLoad] = Pct(s.CpuLoadPct);
        v[F.CpuTemp] = Temp(s.CpuTempC);
        v[F.CpuPower] = Watt(s.CpuPowerW);
        v[F.CpuClock] = s.CpuClockMhz is { } cc ? $"{(cc / 1000).ToString("0.00", Inv)} GHz" : Missing;
        v[F.CpuMaxCore] = Pct(s.CpuMaxCoreLoadPct);

        v[F.RamUsed] = s.RamUsedGb is { } ru ? $"{ru.ToString("0.0", Inv)} GB" : Missing;
        v[F.RamLoad] = Pct(s.RamLoadPct);
        if (s.RamTotalGb is { } rt && s.RamUsedGb is not null) v[F.RamTotal] = $"{rt.ToString("0.0", Inv)} GB";
        v[F.ClockTime] = now.ToString("HH:mm", Inv);

        string? notice = null;
        if (active && stats is null)
            notice = sourceStatus switch
            {
                FrameSourceStatus.NoPermission => Infrastructure.Loc.T("fps.noperm"),
                FrameSourceStatus.Failed => Infrastructure.Loc.T("fps.failed"),
                _ => null,
            };

        return new OverlayModel
        {
            State = state,
            GameName = gameName,
            GamePid = gamePid,
            Values = v,
            Frametimes = active ? stats?.RecentFrametimes ?? [] : [],
            FpsNotice = notice,
            Sensors = s,
            Stats = stats,
        };
    }

    public static string StripExe(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    private static string N0(double? x) => x is { } d && !double.IsNaN(d) ? Math.Round(d).ToString("0", Inv) : Missing;
    private static string Ms(double? x) => x is { } d && !double.IsNaN(d) ? $"{d.ToString("0.0", Inv)} ms" : Missing;
    private static string Pct(double? x) => x is { } d ? $"{Math.Round(d).ToString("0", Inv)}%" : Missing;
    private static string Temp(double? x) => x is { } d ? $"{Math.Round(d).ToString("0", Inv)}°C" : Missing;
    private static string Watt(double? x) => x is { } d ? $"{Math.Round(d).ToString("0", Inv)} W" : Missing;
}
