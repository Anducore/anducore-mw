using System.Globalization;
using System.Resources;

namespace MediaWorks.App.Localization;

/// <summary>Acesso aos strings localizados (Resources/Strings.resx + satélites).</summary>
public static class Strings
{
    private static readonly ResourceManager Rm =
        new("MediaWorks.App.Resources.Strings", typeof(Strings).Assembly);

    /// <summary>Cultura da UI (null = do SO). Definir antes de carregar as janelas.</summary>
    public static CultureInfo? Culture { get; set; }

    public static string Get(string key)
        => Rm.GetString(key, Culture ?? CultureInfo.CurrentUICulture) ?? $"#{key}";
}
