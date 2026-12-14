namespace GameOverlay.Settings;

/// <summary>Position on the 3×3 grid. The first four keep their v1.0 names so old settings.json files load unchanged.</summary>
public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight, TopCenter, MiddleLeft, Center, MiddleRight, BottomCenter }
public enum OverlayLayout { Rows, SingleLine }

/// <summary>Root of settings.json. Every threshold and appearance value lives here.</summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public AppearanceSettings Appearance { get; set; } = new();
    public List<GroupSetting> Groups { get; set; } = FieldCatalog.DefaultGroups();
    public DetectionSettings Detection { get; set; } = new();
    public HotkeySettings Hotkey { get; set; } = new();
    public GeneralSettings General { get; set; } = new();
    public RecordingSettings Recording { get; set; } = new();
}

public sealed class AppearanceSettings
{
    public Corner Corner { get; set; } = Corner.TopLeft;
    public int OffsetX { get; set; } = 12;
    public int OffsetY { get; set; } = 12;
    public OverlayLayout Layout { get; set; } = OverlayLayout.Rows;
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSizePt { get; set; } = 12;
    public string FontWeight { get; set; } = "SemiBold";
    public string ActiveColor { get; set; } = "#00FF00";
    public string IdleColor { get; set; } = "#FFFFFF";
    public double ActiveOpacity { get; set; } = 1.0;
    public double IdleOpacity { get; set; } = 0.35;
    public string OutlineColor { get; set; } = "#000000";
    public double OutlineWidthPx { get; set; } = 1.5;
    /// <summary>Opacity of the small labels (e.g. "1%", group titles) relative to the values.</summary>
    public double LabelOpacity { get; set; } = 0.7;
    public bool ShowWhenIdle { get; set; } = true;
    /// <summary>While a game runs: "game" (the monitor of the game window) or a monitor device name (\\.\DISPLAY2).</summary>
    public string ActiveMonitor { get; set; } = MonitorChoice.Game;
    /// <summary>Without a game: "primary" or a monitor device name. Hidden entirely when ShowWhenIdle is false.</summary>
    public string IdleMonitor { get; set; } = MonitorChoice.Primary;
    public int GraphWidthPx { get; set; } = 220;
    public int GraphHeightPx { get; set; } = 48;
    public int GraphSeconds { get; set; } = 5;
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
    /// <summary>"MB" or "GB" for VRAM.</summary>
    public string MemoryUnit { get; set; } = "GB";
    public bool FirstRunDone { get; set; }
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
