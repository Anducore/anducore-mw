using System.Globalization;
using MediaWorks.App.Infrastructure;

namespace MediaWorks.App.Localization;

/// <summary>Aplica a língua salva (uiLanguage) na inicialização do app.</summary>
public static class LocalizationService
{
    public const string Default = "pt-BR";

    public static string Current => AppSettings.Get("uiLanguage") ?? Default;

    /// <summary>Chamado no startup, antes de criar as janelas.</summary>
    public static void ApplySaved()
    {
        var lang = Current;
        var culture = new CultureInfo(lang);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        Strings.Culture = culture;
    }

    /// <summary>Salva a escolha — exige reinício para reavaliar {loc:Loc}.</summary>
    public static void Set(string lang)
        => AppSettings.Set("uiLanguage", lang);
}
