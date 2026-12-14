using System.IO;
using System.Text.RegularExpressions;
using FoveaHub.Infrastructure;
using FoveaHub.Settings;

namespace FoveaHub.Tests;

public sealed class LocalizationTests
{
    private static string SrcDir()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "FoveaHUB"))) d = d.Parent;
        Assert.NotNull(d);
        return Path.Combine(d!.FullName, "src", "FoveaHUB");
    }

    [Fact]
    public void Every_key_used_in_code_and_xaml_exists()
    {
        var keys = new HashSet<string>();
        foreach (var f in Directory.EnumerateFiles(SrcDir(), "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".cs") || f.EndsWith(".xaml")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            var text = File.ReadAllText(f);
            foreach (Match m in Regex.Matches(text, @"\{ui:T ([\w.]+)\}")) keys.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(text, @"Loc\.[TF]\(""([\w.]+)""")) keys.Add(m.Groups[1].Value);
        }
        foreach (var f in FieldCatalog.Fields) keys.Add("field." + f.Id);
        foreach (var g in FieldCatalog.Groups) keys.Add("group." + g.Id);
        foreach (var c in Enum.GetNames<Corner>()) keys.Add("pos." + c);
        foreach (var p in Presets.All) keys.Add("preset." + p);

        Assert.True(keys.Count > 150, $"only {keys.Count} keys found, the scan is broken");
        // prefixes like Loc.T("field." + id) are covered by the catalog loops above; "key" is the doc comment example
        keys.RemoveWhere(k => k.EndsWith('.') || k == "key");
        var missing = keys.Where(k => !Strings.Table.ContainsKey(k)).OrderBy(k => k).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void Both_languages_are_filled_and_placeholders_match()
    {
        foreach (var (key, (hu, en)) in Strings.Table)
        {
            Assert.False(string.IsNullOrWhiteSpace(hu), key);
            Assert.False(string.IsNullOrWhiteSpace(en), key);
            var ph = new Regex(@"\{\d");
            Assert.Equal(ph.Matches(hu).Count, ph.Matches(en).Count);
        }
    }
}
