using System.Windows.Markup;

namespace MediaWorks.App.Localization;

/// <summary>Markup extension: <c>{loc:Loc K_Chave}</c> → string localizado.</summary>
public sealed class LocExtension : MarkupExtension
{
    public LocExtension() { }
    public LocExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider)
        => Strings.Get(Key);
}
