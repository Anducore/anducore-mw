using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace MediaWorks.App.Infrastructure;

/// <summary>
/// Alterna tema claro/escuro: atualiza as cores das brushes da paleta
/// (referenciadas via DynamicResource) + tema dos controles WPF-UI.
/// Persiste a escolha em %LOCALAPPDATA%/MediaWorks/appsettings.json.
/// </summary>
public static class ThemeService
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MediaWorks", "appsettings.json");

    private static readonly Dictionary<string, (string Dark, string Light)> Palette = new()
    {
        ["BgBrush"] = ("#FF232323", "#FFF5F5F5"),
        ["PanelBrush"] = ("#FF202020", "#FFFAFAFA"),
        ["BorderBrush"] = ("#FF2C2C2C", "#FFD8D8D8"),
        ["AccentBrush"] = ("#FF4CC2FF", "#FF0078D4"),
        ["HoverBrush"] = ("#FF353535", "#FFE5E5E5"),
        ["SelectedBrush"] = ("#FF2F2F2F", "#FFDCEBFA"),
        ["TextBrush"] = ("#FFE8E8E8", "#FF1B1B1B"),
        ["MutedBrush"] = ("#FF8F8F8F", "#FF5F5F5F"),
        ["GuideBrush"] = ("#FF3F3F3F", "#FFC0C0C0"),
        ["StatusBarBrush"] = ("#FF1E1E1E", "#FFECECEC"),
        ["ToolbarBrush"] = ("#FF252525", "#FFF3F3F3"),
        ["ChipBrush"] = ("#FF2E2E2E", "#FFE4E4E4"),
        ["CardBrush"] = ("#FF2A2A2A", "#FFFFFFFF"),
        ["CardBorderBrush"] = ("#FF333333", "#FFD0D0D0"),
        ["ThumbBgBrush"] = ("#FF1B1B1B", "#FFEBEBEB"),
        ["SepBrush"] = ("#FF3A3A3A", "#FFD8D8D8"),
        ["AccentDimBrush"] = ("#FF0A3A5C", "#FFCCE8FF"),
        ["StarBrush"] = ("#FFFFD75E", "#FFB8860B"),
        ["OkBrush"] = ("#FF5FBF77", "#FF107C10"),
    };

    public static bool IsLight { get; private set; }

    /// <summary>Aplica o tema persistido (chamar no startup).</summary>
    public static void ApplySaved()
    {
        var light = false;
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = JsonSerializer.Deserialize<JsonElement>(
                    File.ReadAllText(SettingsPath));
                light = json.TryGetProperty("theme", out var t)
                    && t.GetString() == "light";
            }
        }
        catch { /* settings corrompido — usa dark */ }
        Apply(light);
    }

    /// <summary>Aplica claro ou escuro e persiste.</summary>
    public static void Apply(bool light)
    {
        IsLight = light;
        var res = Application.Current.Resources;
        foreach (var (key, (dark, lightColor)) in Palette)
            res[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                light ? lightColor : dark));
        // cor "pura" usada por efeitos/gradientes (Color, não Brush)
        res["AccentColor"] = ColorConverter.ConvertFromString(
            light ? "#FF0078D4" : "#FF4CC2FF");
        ApplicationThemeManager.Apply(
            light ? ApplicationTheme.Light : ApplicationTheme.Dark,
            WindowBackdropType.Mica, updateAccent: false);
        Save(light);
    }

    private static void Save(bool light)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var json = JsonSerializer.Serialize(new
            {
                theme = light ? "light" : "dark"
            });
            File.WriteAllText(SettingsPath, json);
        }
        catch { /* não crítico */ }
    }
}
