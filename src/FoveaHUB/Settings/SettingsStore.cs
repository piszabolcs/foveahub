using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using FoveaHub.Infrastructure;

namespace FoveaHub.Settings;

/// <summary>Reads and writes %APPDATA%\FoveaHUB\settings.json. A corrupt file is kept as settings.bad.json.</summary>
public sealed class SettingsStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly string _path;

    public AppSettings Current { get; private set; } = new();

    /// <summary>Raised on the caller's thread after Save; every layer re-reads what it needs.</summary>
    public event Action<AppSettings>? Changed;

    public SettingsStore(string? path = null) => _path = path ?? AppPaths.SettingsFile;

    public AppSettings Load()
    {
        AppSettings s;
        try
        {
            if (!File.Exists(_path))
            {
                s = new AppSettings();
                Current = Sanitize(s);
                Write(Current);
                return Current;
            }
            s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Json) ?? throw new JsonException("empty");
            s = Migrate(s);
        }
        catch (Exception ex)
        {
            Log.Error("settings.json is corrupt, using defaults", ex);
            try
            {
                var bad = Path.Combine(Path.GetDirectoryName(_path)!, "settings.bad.json");
                File.Copy(_path, bad, overwrite: true);
                File.Delete(_path);
            }
            catch { /* best effort */ }
            s = new AppSettings();
        }
        Current = Sanitize(s);
        return Current;
    }

    public void Save(AppSettings s)
    {
        Current = Sanitize(s);
        Write(Current);
        Changed?.Invoke(Current);
    }

    private void Write(AppSettings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json));
        File.Move(tmp, _path, overwrite: true);
    }

    public static AppSettings Clone(AppSettings s) =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s, Json), Json)!;

    private static AppSettings Migrate(AppSettings s)
    {
        if (s.SchemaVersion < 2)
        {
            // v1 (GameOverlay) → v2 (FoveaHUB): the new card look, but the user's position, monitors and fields stay.
            var old = s.Appearance ?? new AppearanceSettings();
            var a = new AppearanceSettings
            {
                Corner = old.Corner, OffsetX = old.OffsetX, OffsetY = old.OffsetY, ShowWhenIdle = old.ShowWhenIdle,
                ActiveMonitor = old.ActiveMonitor, IdleMonitor = old.IdleMonitor, GraphSeconds = old.GraphSeconds,
            };
            s.Appearance = a;
            s.Groups = FieldCatalog.MigrateToV2(s.Groups);
            Log.Info("settings.json migrated from schema 1 to 2 (new look, position and fields kept).");
        }
        if (s.SchemaVersion > AppSettings.CurrentSchemaVersion)
            Log.Info($"settings.json schema {s.SchemaVersion} is newer than this app ({AppSettings.CurrentSchemaVersion}); reading what is known.");
        s.SchemaVersion = AppSettings.CurrentSchemaVersion;
        return s;
    }

    /// <summary>Fills nulls and clamps ranges so a hand-edited file cannot break the app.</summary>
    public static AppSettings Sanitize(AppSettings s)
    {
        s.Appearance ??= new();
        s.Detection ??= new();
        s.Hotkey ??= new();
        s.General ??= new();
        s.Recording ??= new();
        s.Ai ??= new();
        s.Groups = FieldCatalog.Normalize(s.Groups);

        // v2.2.0: the AI card gets its own settings; the first time they are a copy of the game card's.
        s.AiAppearance ??= JsonSerializer.Deserialize<AppearanceSettings>(JsonSerializer.Serialize(s.Appearance, Json), Json)!;
        // The AI card has no game window to follow: "game's monitor" means the main monitor.
        if (s.AiAppearance.ActiveMonitor == MonitorChoice.Game || string.IsNullOrWhiteSpace(s.AiAppearance.ActiveMonitor))
            s.AiAppearance.ActiveMonitor = MonitorChoice.Primary;
        s.AiGroups = FieldCatalog.Normalize(s.AiGroups ?? JsonSerializer.Deserialize<List<GroupSetting>>(JsonSerializer.Serialize(s.Groups, Json), Json));

        SanitizeLook(s.Appearance);
        SanitizeLook(s.AiAppearance);

        var d = s.Detection;
        d.FpsThreshold = Math.Clamp(d.FpsThreshold, 1, 1000);
        d.GpuLoadThreshold = Math.Clamp(d.GpuLoadThreshold, 0, 100);
        d.DetectSeconds = Math.Clamp(d.DetectSeconds, 1, 120);
        d.ExitDelaySeconds = Math.Clamp(d.ExitDelaySeconds, 1, 300);
        d.Whitelist = (d.Whitelist ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        d.Blacklist = (d.Blacklist ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        s.General.MemoryUnit = s.General.MemoryUnit == "MB" ? "MB" : "GB";
        s.General.Language = s.General.Language is "hu" or "en" ? s.General.Language : "auto";
        s.General.GpuSelection = string.IsNullOrWhiteSpace(s.General.GpuSelection) ? "auto" : s.General.GpuSelection.Trim();
        s.Recording.RetentionDays = Math.Clamp(s.Recording.RetentionDays, 1, 3650);

        s.Ai ??= new();
        s.Ai.MinVramGb = Math.Clamp(s.Ai.MinVramGb, 0.1, 256);
        s.Ai.MinGpuLoadPct = Math.Clamp(s.Ai.MinGpuLoadPct, 0, 100);
        s.Ai.Processes = (s.Ai.Processes ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (string.IsNullOrWhiteSpace(s.Hotkey.Key)) s.Hotkey = new HotkeySettings();
        return s;
    }

    private static void SanitizeLook(AppearanceSettings a)
    {
        a.FontSizePt = Math.Clamp(a.FontSizePt, 8, 72);
        a.OutlineWidthPx = Math.Clamp(a.OutlineWidthPx, 0, 4);
        a.ActiveOpacity = Math.Clamp(a.ActiveOpacity, 0.05, 1);
        a.IdleOpacity = Math.Clamp(a.IdleOpacity, 0.05, 1);
        a.LabelOpacity = Math.Clamp(a.LabelOpacity, 0.2, 1);
        a.BackgroundOpacity = Math.Clamp(a.BackgroundOpacity, 0, 1);
        a.AccentColor = string.IsNullOrWhiteSpace(a.AccentColor) ? "#22D3EE" : a.AccentColor;
        a.WarnColor = string.IsNullOrWhiteSpace(a.WarnColor) ? "#F59E0B" : a.WarnColor;
        a.BackgroundColor = string.IsNullOrWhiteSpace(a.BackgroundColor) ? "#0B0F14" : a.BackgroundColor;
        a.OffsetX = Math.Clamp(a.OffsetX, 0, 4000);
        a.OffsetY = Math.Clamp(a.OffsetY, 0, 4000);
        a.GraphWidthPx = Math.Clamp(a.GraphWidthPx, 60, 1200);
        a.GraphHeightPx = Math.Clamp(a.GraphHeightPx, 16, 400);
        a.GraphSeconds = Math.Clamp(a.GraphSeconds, 1, 10);
        a.FontFamily = string.IsNullOrWhiteSpace(a.FontFamily) ? "Segoe UI" : a.FontFamily;
        a.FontWeight = string.IsNullOrWhiteSpace(a.FontWeight) ? "SemiBold" : a.FontWeight;
        a.ActiveMonitor = string.IsNullOrWhiteSpace(a.ActiveMonitor) ? MonitorChoice.Game : a.ActiveMonitor;
        a.IdleMonitor = string.IsNullOrWhiteSpace(a.IdleMonitor) ? MonitorChoice.Primary : a.IdleMonitor;
        if (!Enum.IsDefined(a.Corner)) a.Corner = Corner.TopLeft;
    }
}
