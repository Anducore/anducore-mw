using System.Windows;
using System.Windows.Controls;
using MediaWorks.App.Infrastructure;
using MediaWorks.Services;

namespace MediaWorks.App.Views;

public partial class OptionsDialog
{
    public OptionsDialog(string catalogInfo)
    {
        InitializeComponent();
        ThemeBox.SelectedIndex = ThemeService.IsLight ? 0 : 1;
        LangBox.SelectedIndex = Localization.LocalizationService.Current == "en" ? 1 : 0;
        LangBox.SelectionChanged += (_, _) =>
        {
            if (LangBox.SelectedItem is ComboBoxItem { Tag: string tag }
                && tag != Localization.LocalizationService.Current)
                Localization.LocalizationService.Set(tag);
        };
        CheckUpdatesBox.IsChecked = AppSettings.Get("checkUpdatesOnStart", true);
        AutoIndexBox.IsChecked = AppSettings.Get("autoIndexOnNavigate", true);
        RememberCatalogBox.IsChecked = AppSettings.Get("rememberCatalog", true);
        RememberFolderBox.IsChecked = AppSettings.Get("rememberFolder", true);
        WatchBox.IsChecked = AppSettings.Get("watchFolders", true);
        XmpBox.IsChecked = AppSettings.Get("writeXmpSidecars", false);
        AiBox.SelectedIndex = AppSettings.Get("aiProvider") switch
        { "onnx" => 1, "api" => 2, _ => 0 };
        AiEndpointBox.Text = AppSettings.Get("aiEndpoint") ?? "";
        AiModelBox.Text = AppSettings.Get("aiModel") ?? "";
        AiModelDirBox.Text = AppSettings.Get("aiModelDir") ?? "";
        // exibe marcador se houver chave salva — nunca exibe o segredo
        AiApiKeyBox.Password = ProtectedSecrets.Unseal(
            AppSettings.Get("aiApiKey")) is { Length: > 0 } ? "••••••••" : "";
        CatalogText.Text = catalogInfo;
        ThemeBox.SelectionChanged += OnThemeChanged;
        CheckUpdatesBox.Checked += (_, _) => AppSettings.Set("checkUpdatesOnStart", true);
        CheckUpdatesBox.Unchecked += (_, _) => AppSettings.Set("checkUpdatesOnStart", false);
        AutoIndexBox.Checked += (_, _) => AppSettings.Set("autoIndexOnNavigate", true);
        AutoIndexBox.Unchecked += (_, _) => AppSettings.Set("autoIndexOnNavigate", false);
        RememberCatalogBox.Checked += (_, _) => AppSettings.Set("rememberCatalog", true);
        RememberCatalogBox.Unchecked += (_, _) => AppSettings.Set("rememberCatalog", false);
        RememberFolderBox.Checked += (_, _) => AppSettings.Set("rememberFolder", true);
        RememberFolderBox.Unchecked += (_, _) => AppSettings.Set("rememberFolder", false);
        WatchBox.Checked += (_, _) => AppSettings.Set("watchFolders", true);
        WatchBox.Unchecked += (_, _) => AppSettings.Set("watchFolders", false);
        AiBox.SelectionChanged += (_, _) =>
        {
            var tag = (AiBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "none";
            AppSettings.Set("aiProvider", tag);
            var api = tag == "api";
            AiEndpointBox.IsEnabled = api;
            AiModelBox.IsEnabled = api;
            AiApiKeyBox.IsEnabled = api;
            AiModelDirBox.IsEnabled = tag == "onnx";
        };
        AiEndpointBox.LostFocus += (_, _) =>
            AppSettings.Set("aiEndpoint", AiEndpointBox.Text.Trim());
        AiModelBox.LostFocus += (_, _) =>
            AppSettings.Set("aiModel", AiModelBox.Text.Trim());
        AiModelDirBox.LostFocus += (_, _) =>
            AppSettings.Set("aiModelDir", AiModelDirBox.Text.Trim());
        AiApiKeyBox.LostFocus += (_, _) =>
        {
            // só regrava se o usuário digitou algo diferente do marcador
            if (AiApiKeyBox.Password is { Length: > 0 } p && p != "••••••••")
                AppSettings.Set("aiApiKey", ProtectedSecrets.Seal(p));
            else if (AiApiKeyBox.Password.Length == 0)
                AppSettings.Set("aiApiKey", null);
        };
        {
            var tag = (AiBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "none";
            AiEndpointBox.IsEnabled = tag == "api";
            AiModelBox.IsEnabled = tag == "api";
            AiApiKeyBox.IsEnabled = tag == "api";
            AiModelDirBox.IsEnabled = tag == "onnx";
        }
        XmpBox.Checked += (_, _) => AppSettings.Set("writeXmpSidecars", true);
        XmpBox.Unchecked += (_, _) => AppSettings.Set("writeXmpSidecars", false);
        CrashBox.IsChecked = AppSettings.Get("crashReporting", false);
        CrashBox.Checked += (_, _) => AppSettings.Set("crashReporting", true);
        CrashBox.Unchecked += (_, _) => AppSettings.Set("crashReporting", false);
        FfmpegPathBox.Text = AppSettings.Get("ffmpegPath") ?? "";
        FfmpegSeekBox.Text = AppSettings.Get("ffmpegSeek") ?? "10";
        FfmpegPathBox.LostFocus += (_, _) =>
        {
            var p = FfmpegPathBox.Text.Trim();
            AppSettings.Set("ffmpegPath", p.Length == 0 ? null : p);
            Services.Thumbnails.FfmpegThumbnailService.FfmpegPath =
                p.Length == 0 ? null : p;
            Services.Thumbnails.FfmpegThumbnailService.ResetCache();
        };
        FfmpegSeekBox.LostFocus += (_, _) =>
        {
            if (int.TryParse(FfmpegSeekBox.Text, out var s))
            {
                s = Math.Clamp(s, 0, 36000);
                FfmpegSeekBox.Text = s.ToString();
                AppSettings.Set("ffmpegSeek", s.ToString());
                Services.Thumbnails.FfmpegThumbnailService.SeekSeconds = s;
            }
        };
        for (var i = 1; i <= 15; i++) SlideSecsBox.Items.Add($"{i}s");
        SlideSecsBox.Text =
            $"{(int.TryParse(AppSettings.Get("slideshowSeconds"), out var ss) ? ss : 4)}s";
        SlideShuffleBox.IsChecked = AppSettings.Get("slideshowShuffle", false);
        SlideSecsBox.SelectionChanged += (_, _) =>
        {
            if (int.TryParse(SlideSecsBox.Text.TrimEnd('s'), out var secs))
                AppSettings.Set("slideshowSeconds", Math.Clamp(secs, 1, 60));
        };
        SlideShuffleBox.Checked += (_, _) => AppSettings.Set("slideshowShuffle", true);
        SlideShuffleBox.Unchecked += (_, _) => AppSettings.Set("slideshowShuffle", false);
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeBox.SelectedItem is ComboBoxItem { Tag: string tag })
            ThemeService.Apply(tag == "light");
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
