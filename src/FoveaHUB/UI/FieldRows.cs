using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using FoveaHub.Overlay;
using FoveaHub.Settings;

namespace FoveaHub.UI;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Editable view of one overlay field in the settings list.</summary>
public sealed class FieldRow(FieldSetting setting, FieldInfo info) : Observable
{
    public FieldSetting Setting { get; } = setting;
    public string Description { get; } = Infrastructure.Loc.T("field." + info.Id);

    public bool Enabled
    {
        get => Setting.Enabled;
        set { Setting.Enabled = value; Raise(); }
    }

    public string Label
    {
        get => Setting.Label;
        set { Setting.Label = value ?? ""; Raise(); }
    }

    public string? Color
    {
        get => Setting.Color;
        set { Setting.Color = string.IsNullOrWhiteSpace(value) ? null : value; Raise(); Raise(nameof(ColorBrush)); Raise(nameof(HasOwnColor)); }
    }

    public bool HasOwnColor => Setting.Color is not null;

    /// <summary>Own colour, or a checker-like neutral when it follows the state colour.</summary>
    public Brush ColorBrush => OverlayView.ParseBrush(Setting.Color) ?? NoColor;

    private static readonly Brush NoColor = MakeNoColor();
    private static Brush MakeNoColor()
    {
        var b = new LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x3A, 0x3F, 0x48), System.Windows.Media.Color.FromRgb(0x22, 0x25, 0x2B), 45);
        b.Freeze();
        return b;
    }
}

/// <summary>Editable view of one group (one overlay row).</summary>
public sealed class GroupRow : Observable
{
    public GroupSetting Setting { get; }
    public string Description { get; }
    public bool HasTitle { get; }
    public ObservableCollection<FieldRow> Fields { get; }

    public GroupRow(GroupSetting setting)
    {
        Setting = setting;
        var info = FieldCatalog.Groups.First(g => g.Id == setting.Id);
        Description = Infrastructure.Loc.T("group." + info.Id);
        HasTitle = setting.Id is not ("graph");
        Fields = new ObservableCollection<FieldRow>(setting.Fields.Select(f => new FieldRow(f, FieldCatalog.Get(f.Id)!)));
    }

    public string Title
    {
        get => Setting.Title;
        set { Setting.Title = value ?? ""; Raise(); }
    }

    /// <summary>Writes the current order back to the settings object.</summary>
    public void Sync() => Setting.Fields = Fields.Select(f => f.Setting).ToList();
}
