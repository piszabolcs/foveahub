namespace GameOverlay.Settings;

/// <summary>Every value the overlay can show. Ids are stored in settings.json, so never rename one.</summary>
public static class F
{
    public const string Fps = "fps", Frametime = "frametime", Low1 = "low1", Low01 = "low01", P99 = "p99ft", AvgFps = "avgfps";
    public const string GpuLoad = "gpuload", GpuTemp = "gputemp", GpuHotspot = "gpuhotspot", GpuMemTemp = "gpumemtemp",
        GpuClock = "gpuclock", GpuPower = "gpupower", Vram = "vram";
    public const string CpuLoad = "cpuload", CpuTemp = "cputemp", CpuPower = "cpupower", CpuClock = "cpuclock", CpuMaxCore = "cpumaxcore";
    public const string RamUsed = "ramused", RamLoad = "ramload";
    public const string GameName = "gamename", ClockTime = "clock", SessionTime = "sessiontime";
    public const string Graph = "graph";
}

/// <param name="Template">Widest expected value; the cell is sized to it so the overlay never jitters.</param>
public sealed record FieldInfo(string Id, string Group, string Description, string DefaultLabel, bool DefaultEnabled, string Template, bool NeedsGame);

public sealed record GroupInfo(string Id, string DefaultTitle, string Description);

public static class FieldCatalog
{
    public static readonly IReadOnlyList<GroupInfo> Groups =
    [
        new("fps", "FPS", "Képkockák"),
        new("gpu", "GPU", "Videokártya"),
        new("cpu", "CPU", "Processzor"),
        new("ram", "RAM", "Memória"),
        new("misc", "", "Egyéb"),
        new("graph", "", "Grafikon"),
    ];

    public static readonly IReadOnlyList<FieldInfo> Fields =
    [
        new(F.Fps,        "fps", "FPS",                                   "",     true,  "888", true),
        new(F.Frametime,  "fps", "Frametime (ms)",                        "",     true,  "88.8 ms", true),
        new(F.Low1,       "fps", "1% low FPS",                            "1%",   false, "888", true),
        new(F.Low01,      "fps", "0.1% low FPS",                          "0.1%", false, "888", true),
        new(F.P99,        "fps", "99. percentilis frametime",             "p99",  false, "88.8 ms", true),
        new(F.AvgFps,     "fps", "Átlag FPS a játékmenet eleje óta",      "átl",  false, "888", true),

        new(F.GpuLoad,    "gpu", "GPU terhelés",                          "",     true,  "100%", false),
        new(F.GpuTemp,    "gpu", "GPU hőfok",                             "",     true,  "188°C", false),
        new(F.GpuHotspot, "gpu", "GPU hotspot hőfok (nem minden kártyán)", "hot", false, "188°C", false),
        new(F.GpuMemTemp, "gpu", "VRAM hőfok",                            "mem",  false, "188°C", false),
        new(F.GpuClock,   "gpu", "GPU órajel",                            "",     false, "8888 MHz", false),
        new(F.GpuPower,   "gpu", "GPU fogyasztás",                        "",     false, "888 W", false),
        new(F.Vram,       "gpu", "VRAM használat",                        "",     false, "88.8 GB", false),

        new(F.CpuLoad,    "cpu", "CPU terhelés (összes mag)",             "",     true,  "100%", false),
        new(F.CpuTemp,    "cpu", "CPU hőfok",                             "",     true,  "188°C", false),
        new(F.CpuPower,   "cpu", "CPU fogyasztás",                        "",     false, "888 W", false),
        new(F.CpuClock,   "cpu", "CPU órajel (átlag)",                    "",     false, "8.88 GHz", false),
        new(F.CpuMaxCore, "cpu", "Legterheltebb szál terhelése",          "max",  false, "100%", false),

        new(F.RamUsed,    "ram", "RAM használat (GB)",                    "",     true,  "88.8 GB", false),
        new(F.RamLoad,    "ram", "RAM használat (%)",                     "",     false, "100%", false),

        new(F.GameName,   "misc", "Játék neve",                           "",     false, "", true),
        new(F.ClockTime,  "misc", "Pontos idő",                           "",     false, "88:88", false),
        new(F.SessionTime,"misc", "Játékidő",                             "",     false, "8:88:88", true),

        new(F.Graph,      "graph", "Frametime grafikon",                  "",     false, "", true),
    ];

    private static readonly Dictionary<string, FieldInfo> ById = Fields.ToDictionary(f => f.Id);

    public static FieldInfo? Get(string id) => ById.GetValueOrDefault(id);

    public static List<GroupSetting> DefaultGroups() =>
        Groups.Select(g => new GroupSetting
        {
            Id = g.Id,
            Title = g.DefaultTitle,
            Fields = Fields.Where(f => f.Group == g.Id)
                .Select(f => new FieldSetting { Id = f.Id, Enabled = f.DefaultEnabled, Label = f.DefaultLabel })
                .ToList(),
        }).ToList();

    /// <summary>
    /// Brings a loaded group list in line with the catalog: unknown ids are dropped,
    /// missing groups and fields are appended with defaults, a field sits in its own group.
    /// User order, labels and colours are kept.
    /// </summary>
    public static List<GroupSetting> Normalize(List<GroupSetting>? groups)
    {
        groups ??= [];
        var result = new List<GroupSetting>();
        var seenGroups = new HashSet<string>();
        foreach (var g in groups)
        {
            if (g is null || !Groups.Any(x => x.Id == g.Id) || !seenGroups.Add(g.Id)) continue;
            var seen = new HashSet<string>();
            var fields = (g.Fields ?? []).Where(f => f is not null && Get(f.Id)?.Group == g.Id && seen.Add(f.Id)).ToList();
            foreach (var f in Fields.Where(f => f.Group == g.Id && !seen.Contains(f.Id)))
                fields.Add(new FieldSetting { Id = f.Id, Enabled = f.DefaultEnabled, Label = f.DefaultLabel });
            result.Add(new GroupSetting { Id = g.Id, Title = g.Title ?? "", Fields = fields });
        }
        foreach (var gi in Groups.Where(g => !seenGroups.Contains(g.Id)))
            result.Add(DefaultGroups().First(d => d.Id == gi.Id));
        return result;
    }

    /// <summary>Processes that render but are never games. Extended beyond the spec list: launchers and Electron apps render continuously.</summary>
    public static readonly IReadOnlyList<string> BuiltInBlacklist =
    [
        "dwm.exe", "explorer.exe",
        "chrome.exe", "msedge.exe", "firefox.exe", "opera.exe", "opera_gx.exe", "brave.exe", "vivaldi.exe", "msedgewebview2.exe",
        "Discord.exe", "obs64.exe", "Spotify.exe", "vlc.exe", "mpc-hc64.exe",
        "steam.exe", "steamwebhelper.exe", "EpicGamesLauncher.exe", "EpicWebHelper.exe", "Battle.net.exe", "GalaxyClient.exe",
        "EADesktop.exe", "UbisoftConnect.exe", "upc.exe", "RiotClientUx.exe", "RiotClientServices.exe",
        "claude.exe", "Code.exe", "Teams.exe", "ms-teams.exe", "Slack.exe", "WhatsApp.exe", "Telegram.exe",
        "NVIDIA app.exe", "NVIDIA Overlay.exe", "nvcontainer.exe", "FrameView.exe",
        "ShellExperienceHost.exe", "StartMenuExperienceHost.exe", "SearchHost.exe", "TextInputHost.exe",
        "ApplicationFrameHost.exe", "LockApp.exe", "Widgets.exe", "SystemSettings.exe", "PresentMon.exe", "GameOverlay.exe",
    ];
}
