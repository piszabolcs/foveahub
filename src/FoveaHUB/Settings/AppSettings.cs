namespace FoveaHub.Settings;

/// <summary>Position on the 3Ă—3 grid. The first four keep their v1.0 names so old settings.json files load unchanged.</summary>
public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight, TopCenter, MiddleLeft, Center, MiddleRight, BottomCenter }
public enum OverlayLayout { Rows, SingleLine }

/// <summary>Root of settings.json. Every threshold and appearance value lives here.</summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public AppearanceSettings Appearance { get; set; } = new();
    public List<GroupSetting> Groups { get; set; } = FieldCatalog.DefaultGroups();
    public DetectionSettings Detection { get; set; } = new();
    public HotkeySettings Hotkey { get; set; } = new();
    public GeneralSettings General { get; set; } = new();
    public RecordingSettings Recording { get; set; } = new();
    public AiSettings Ai { get; set; } = new();

    /// <summary>The AI card's own look, monitor (ActiveMonitor: "primary" or a device name) and position. Null until first load fills it.</summary>
    public AppearanceSettings? AiAppearance { get; set; }
    /// <summary>The AI card's own fields. Null until first load fills it.</summary>
    public List<GroupSetting>? AiGroups { get; set; }

    /// <summary>
    /// The settings the overlay uses in <paramref name="state"/>: in AI mode a shallow copy whose Appearance and Groups
    /// are the AI card's; otherwise this object itself.
    /// </summary>
    public AppSettings ForState(global::FoveaHub.Detection.OverlayState state)
    {
        if (state != global::FoveaHub.Detection.OverlayState.Ai) return this;
        return new AppSettings
        {
            SchemaVersion = SchemaVersion, Appearance = AiAppearance ?? Appearance, Groups = AiGroups ?? Groups,
            Detection = Detection, Hotkey = Hotkey, General = General, Recording = Recording, Ai = Ai,
            AiAppearance = AiAppearance, AiGroups = AiGroups,
        };
    }
}

public sealed class AppearanceSettings
{
    public Corner Corner { get; set; } = Corner.TopRight;
    public int OffsetX { get; set; } = 24;
    public int OffsetY { get; set; } = 24;
    public OverlayLayout Layout { get; set; } = OverlayLayout.Rows;
    public string FontFamily { get; set; } = "Cascadia Mono";
    public double FontSizePt { get; set; } = 11;
    public string FontWeight { get; set; } = "Normal";
    /// <summary>Value colour while a game runs.</summary>
    public string ActiveColor { get; set; } = "#F1F5F9";
    /// <summary>Value colour without a game.</summary>
    public string IdleColor { get; set; } = "#F1F5F9";
    /// <summary>Captions, row titles, icons, the graph line and the border.</summary>
    public string AccentColor { get; set; } = "#22D3EE";
    /// <summary>The 1% / 0.1% low numbers (unless the field has its own colour).</summary>
    public string WarnColor { get; set; } = "#F59E0B";
    public string BackgroundColor { get; set; } = "#0B0F14";
    public double BackgroundOpacity { get; set; } = 0.78;
    public double ActiveOpacity { get; set; } = 1.0;
    public double IdleOpacity { get; set; } = 0.6;
    /// <summary>Text outline, used only without the background panel (text straight on the game).</summary>
    public string OutlineColor { get; set; } = "#000000";
    public double OutlineWidthPx { get; set; } = 1.5;
    /// <summary>Opacity of the small labels (e.g. "1%", group titles) relative to the values.</summary>
    public double LabelOpacity { get; set; } = 0.8;

    public bool ShowBackground { get; set; } = true;
    public bool ShowBorder { get; set; } = true;
    /// <summary>FPS group as big numbers with captions under them (only in the row layout).</summary>
    public bool HeroNumbers { get; set; } = true;
    public bool ShowIcons { get; set; } = true;
    public bool GraphFrame { get; set; } = true;
    public bool ShowFooter { get; set; } = true;
    /// <summary>"11.2 GB / 16.0 GB" instead of "11.2 GB" for VRAM and RAM.</summary>
    public bool ShowMemoryTotal { get; set; } = true;

    public bool ShowWhenIdle { get; set; } = true;
    /// <summary>While a game runs: "game" (the monitor of the game window) or a monitor device name (\\.\DISPLAY2).</summary>
    public string ActiveMonitor { get; set; } = MonitorChoice.Game;
    /// <summary>Without a game: "primary" or a monitor device name. Hidden entirely when ShowWhenIdle is false.</summary>
    public string IdleMonitor { get; set; } = MonitorChoice.Primary;
    public int GraphWidthPx { get; set; } = 280;
    public int GraphHeightPx { get; set; } = 56;
    public int GraphSeconds { get; set; } = 5;

    /// <summary>Copies only the look (colours, font, panel switches), not the position, monitors or graph size.</summary>
    public void ApplyLook(AppearanceSettings p)
    {
        Layout = p.Layout; FontFamily = p.FontFamily; FontSizePt = p.FontSizePt; FontWeight = p.FontWeight;
        ActiveColor = p.ActiveColor; IdleColor = p.IdleColor; AccentColor = p.AccentColor; WarnColor = p.WarnColor;
        BackgroundColor = p.BackgroundColor; BackgroundOpacity = p.BackgroundOpacity; OutlineColor = p.OutlineColor;
        OutlineWidthPx = p.OutlineWidthPx; LabelOpacity = p.LabelOpacity; ShowBackground = p.ShowBackground;
        ShowBorder = p.ShowBorder; HeroNumbers = p.HeroNumbers; ShowIcons = p.ShowIcons; GraphFrame = p.GraphFrame;
        ShowFooter = p.ShowFooter; ShowMemoryTotal = p.ShowMemoryTotal;
    }
}

/// <summary>Ready-made looks for the Appearance page.</summary>
public static class Presets
{
    public const string Cyan = "cyan", Mono = "mono", Amber = "amber", Compact = "compact", Classic = "classic";
    public static readonly string[] All = [Cyan, Mono, Amber, Compact, Classic];

    public static AppearanceSettings Get(string id) => id switch
    {
        Mono => new AppearanceSettings { AccentColor = "#CBD5E1", WarnColor = "#FFFFFF", ActiveColor = "#FFFFFF", IdleColor = "#E2E8F0", BackgroundColor = "#000000", BackgroundOpacity = 0.7 },
        Amber => new AppearanceSettings { AccentColor = "#F59E0B", WarnColor = "#F87171", ActiveColor = "#FEF3C7", IdleColor = "#FDE68A", BackgroundColor = "#140E05", BackgroundOpacity = 0.8 },
        Compact => new AppearanceSettings
        {
            Layout = OverlayLayout.SingleLine, ShowBackground = false, ShowBorder = false, HeroNumbers = false, ShowIcons = false,
            GraphFrame = false, ShowFooter = false, ShowMemoryTotal = false, FontFamily = "Cascadia Mono", FontSizePt = 10,
            FontWeight = "SemiBold", ActiveColor = "#F1F5F9", OutlineWidthPx = 1.5,
        },
        Classic => new AppearanceSettings
        {
            ShowBackground = false, ShowBorder = false, HeroNumbers = false, ShowIcons = false, GraphFrame = false, ShowFooter = false,
            ShowMemoryTotal = false, FontFamily = "Segoe UI", FontSizePt = 12, FontWeight = "SemiBold", ActiveColor = "#00FF00",
            IdleColor = "#FFFFFF", AccentColor = "#00FF00", WarnColor = "#00FF00", LabelOpacity = 0.7, OutlineWidthPx = 1.5,
        },
        _ => new AppearanceSettings(),
    };
}
public sealed class GroupSetting
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public List<FieldSetting> Fields { get; set; } = [];
}

public sealed class FieldSetting
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; }
    public string Label { get; set; } = "";
    /// <summary>Own colour (#RRGGBB) or null for the state colour.</summary>
    public string? Color { get; set; }
}

public sealed class DetectionSettings
{
    public double FpsThreshold { get; set; } = 20;
    public double GpuLoadThreshold { get; set; } = 40;
    public double DetectSeconds { get; set; } = 5;
    public double ExitDelaySeconds { get; set; } = 10;
    public List<string> Whitelist { get; set; } = [];
    public List<string> Blacklist { get; set; } = [];
}

public sealed class HotkeySettings
{
    /// <summary>System.Windows.Input.ModifierKeys flags.</summary>
    public int Modifiers { get; set; } = 2 | 4; // Control | Shift
    /// <summary>System.Windows.Input.Key name.</summary>
    public string Key { get; set; } = "F10";
}

public sealed class GeneralSettings
{
    public bool StartWithWindows { get; set; } = true;
    /// <summary>"auto" (Windows display language), "hu" or "en".</summary>
    public string Language { get; set; } = "auto";
    /// <summary>"MB" or "GB" for VRAM.</summary>
    public string MemoryUnit { get; set; } = "GB";
    /// <summary>"auto" (busiest dedicated GPU) or a LibreHardwareMonitor GPU identifier such as "/gpu-nvidia/0".</summary>
    public string GpuSelection { get; set; } = "auto";
    public bool FirstRunDone { get; set; }
}

/// <summary>AI mode: a card of its own while a local model runs on the GPU (and no game does).</summary>
public sealed class AiSettings
{
    public bool Enabled { get; set; } = true;
    /// <summary>A process counts as AI work from this much dedicated video memory...</summary>
    public double MinVramGb { get; set; } = 1.0;
    /// <summary>...while the GPU is at least this busy, or right away when it is a known AI program.</summary>
    public double MinGpuLoadPct { get; set; } = 30;
    /// <summary>Known AI programs (exe names). They switch AI mode on by their video memory alone.</summary>
    public List<string> Processes { get; set; } = [.. DefaultProcesses];
    /// <summary>Ask Ollama (127.0.0.1:11434) and LM Studio (127.0.0.1:1234) which model is loaded.</summary>
    public bool QueryModelServers { get; set; } = true;

    public static readonly string[] DefaultProcesses =
    [
        "ollama.exe", "ollama_llama_server.exe", "llama-server.exe", "llama-cli.exe", "LM Studio.exe", "lms.exe",
        "koboldcpp.exe", "jan.exe", "GPT4All.exe", "python.exe", "pythonw.exe", "invokeai.exe", "text-generation-launcher.exe",
    ];
}

public sealed class RecordingSettings
{
    public bool Enabled { get; set; } = true;
    public bool SaveFrames { get; set; } = true;
    public int RetentionDays { get; set; } = 30;
}

public static class MonitorChoice
{
    public const string Game = "game", Primary = "primary";
}
