using System.ComponentModel;
using System.Globalization;

namespace FoveaHub.Infrastructure;

/// <summary>
/// Hungarian / English UI text. "auto" follows the Windows display language (Hungarian → hu, anything else → en).
/// XAML binds through the indexer ({ui:T key}), so switching the language updates every open window at once.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();
    public static string Lang { get; private set; } = Detect();
    public static event Action? Changed;
    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => T(key);

    public static string T(string key) =>
        Strings.Table.TryGetValue(key, out var v) ? (Lang == "en" ? v.En : v.Hu) : key;

    public static string F(string key, params object?[] args) => string.Format(CultureInfo.InvariantCulture, T(key), args);

    /// <summary>"auto", "hu" or "en".</summary>
    public static void Apply(string? setting)
    {
        var lang = setting is "hu" or "en" ? setting : Detect();
        if (lang == Lang) return;
        Lang = lang;
        Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs("Item[]"));
        Changed?.Invoke();
    }

    private static string Detect() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("hu", StringComparison.OrdinalIgnoreCase) ? "hu" : "en";
}
