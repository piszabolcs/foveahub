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
    /// <summary>AI mode graph: GPU load samples (0..100), oldest first.</summary>
    public double[] LoadHistory { get; init; } = [];
}

/// <summary>What the AI card needs beyond the sensors.</summary>
public sealed record AiContext(string? ProcessName, IReadOnlyList<LoadedModel> Models, TimeSpan Session, double? EnergyWh, double[] LoadHistory)
{
    public static readonly AiContext None = new(null, [], TimeSpan.Zero, null, []);
}

/// <summary>Builds the 4 Hz OverlayModel: rounding and formatting only, no state.</summary>
public static class OverlayModelBuilder
{
    public const string Missing = "--";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static OverlayModel Build(OverlayState state, string? gameName, int? gamePid, FrameStats? stats,
        long sessionStartFrames, double sessionStartMs, TimeSpan sessionTime, SensorSnapshot s,
        FrameSourceStatus sourceStatus, GeneralSettings general, DateTime now, AiContext? ai = null)
    {
        var v = new Dictionary<string, string>();
        bool active = state == OverlayState.Active;
        ai ??= AiContext.None;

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
            v[F.SessionTime] = Duration(sessionTime);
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

        // GPU details (most need NVIDIA) and the AI card
        v[F.GpuMemCtrl] = Pct(s.GpuMemCtrlLoadPct);
        v[F.GpuPowerLimit] = s.GpuPowerW is { } pw && s.GpuPowerLimitW is { } pl and > 0
            ? $"{Math.Round(pw).ToString("0", Inv)} / {Math.Round(pl).ToString("0", Inv)} W ({Math.Round(pw / pl * 100).ToString("0", Inv)}%)"
            : Watt(s.GpuPowerW);
        v[F.GpuThrottle] = s.GpuThrottleReasons is { } tr ? Infrastructure.Loc.T("thr." + NvmlSource.ReasonKey(tr)) : Missing;
        v[F.GpuPState] = s.GpuPState is { } ps ? $"P{ps}" : Missing;
        v[F.Pcie] = s.PcieRxMBs is { } rx && s.PcieTxMBs is { } tx
            ? $"↓ {rx.ToString(rx < 10 ? "0.0" : "0", Inv)} ↑ {tx.ToString(tx < 10 ? "0.0" : "0", Inv)} MB/s"
            : Missing;
        v[F.AiModel] = ModelText(ai);
        v[F.AiVramTop] = TopVram(s.GpuProcesses);
        var session = Duration(ai.Session);
        v[F.AiSession] = ai.EnergyWh is { } wh ? $"{session} · {wh.ToString(wh < 100 ? "0.0" : "0", Inv)} Wh" : session;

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
            LoadHistory = state == OverlayState.Ai ? ai.LoadHistory : [],
        };
    }

    private static string Duration(TimeSpan t) => t.TotalHours >= 1
        ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
        : $"{t.Minutes}:{t.Seconds:00}";

    /// <summary>"llama3.1:8b · 100% GPU" (Ollama tells the VRAM share), "qwen2.5-7b (LM Studio)", or the AI program's name.</summary>
    public static string ModelText(AiContext ai)
    {
        if (ai.Models.Count > 0)
        {
            var m = ai.Models[0];
            var more = ai.Models.Count > 1 ? $" +{ai.Models.Count - 1}" : "";
            if (m.SizeGb is { } size and > 0 && m.VramGb is { } vram)
                return $"{m.Name}{more} · {Math.Round(Math.Clamp(vram / size, 0, 1) * 100).ToString("0", Inv)}% GPU";
            return $"{m.Name}{more} ({m.Server})";
        }
        return ai.ProcessName is { } p ? StripExe(p) : Missing;
    }

    /// <summary>The three largest video memory users: "ollama 5.1 GB · python 0.8 GB".</summary>
    public static string TopVram(IReadOnlyList<GpuProcess> processes)
    {
        var top = processes.Where(p => p.DedicatedMb >= 100).OrderByDescending(p => p.DedicatedMb).Take(3)
            .Select(p => $"{StripExe(p.Name)} {(p.DedicatedMb / 1024).ToString("0.0", Inv)} GB").ToList();
        return top.Count > 0 ? string.Join(" · ", top) : Missing;
    }

    public static string StripExe(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    private static string N0(double? x) => x is { } d && !double.IsNaN(d) ? Math.Round(d).ToString("0", Inv) : Missing;
    private static string Ms(double? x) => x is { } d && !double.IsNaN(d) ? $"{d.ToString("0.0", Inv)} ms" : Missing;
    private static string Pct(double? x) => x is { } d ? $"{Math.Round(d).ToString("0", Inv)}%" : Missing;
    private static string Temp(double? x) => x is { } d ? $"{Math.Round(d).ToString("0", Inv)}°C" : Missing;
    private static string Watt(double? x) => x is { } d ? $"{Math.Round(d).ToString("0", Inv)} W" : Missing;
}
