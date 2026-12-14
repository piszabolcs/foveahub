using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using FoveaHub.Overlay;

namespace FoveaHub.UI;

/// <summary>"#RRGGBB" → Brush (transparent when invalid).</summary>
public sealed class HexToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        OverlayView.ParseBrush(value as string) ?? (object)Brushes.Transparent;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Enum ↔ RadioButton.IsChecked (ConverterParameter = enum member name).</summary>
public sealed class EnumMatchConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value?.ToString() == parameter as string;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Enum.Parse(targetType, (string)parameter) : Binding.DoNothing;
}

/// <summary>Opacity 0..1 shown as a percentage.</summary>
public sealed class PercentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double d ? $"{Math.Round(d * 100)}%" : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Number within [Min, Max]; anything else turns the box red and blocks saving.</summary>
public sealed class RangeRule : ValidationRule
{
    public double Min { get; set; } = double.MinValue;
    public double Max { get; set; } = double.MaxValue;
    public bool Integer { get; set; }

    public override ValidationResult Validate(object value, CultureInfo cultureInfo)
    {
        var text = (value as string ?? "").Trim().Replace(',', '.');
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            return new ValidationResult(false, Infrastructure.Loc.T("val.number"));
        if (Integer && d != Math.Floor(d)) return new ValidationResult(false, Infrastructure.Loc.T("val.integer"));
        if (d < Min || d > Max) return new ValidationResult(false, Infrastructure.Loc.F("val.range", Min, Max));
        return ValidationResult.ValidResult;
    }
}

public sealed class HexColorRule : ValidationRule
{
    public override ValidationResult Validate(object value, CultureInfo cultureInfo) =>
        OverlayView.ParseBrush(value as string) is not null && (value as string)!.StartsWith('#')
            ? ValidationResult.ValidResult
            : new ValidationResult(false, Infrastructure.Loc.T("val.color"));
}
