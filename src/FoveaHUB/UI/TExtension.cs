using System.Windows.Data;
using System.Windows.Markup;
using FoveaHub.Infrastructure;

namespace FoveaHub.UI;

/// <summary>{ui:T key}: a live-updating translated string (see Loc).</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
