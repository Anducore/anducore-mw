using System.Windows;
using System.Windows.Controls;
using MediaWorks.App.Infrastructure;

namespace MediaWorks.App.Views;

public partial class OptionsDialog
{
    public OptionsDialog(string catalogInfo)
    {
        InitializeComponent();
        ThemeBox.SelectedIndex = ThemeService.IsLight ? 0 : 1;
        CheckUpdatesBox.IsChecked = AppSettings.Get("checkUpdatesOnStart", true);
        WatchBox.IsChecked = AppSettings.Get("watchFolders", true);
        XmpBox.IsChecked = AppSettings.Get("writeXmpSidecars", false);
        AiBox.SelectedIndex = AppSettings.Get("aiProvider") switch
        { "onnx" => 1, "api" => 2, _ => 0 };
        AiEndpointBox.Text = AppSettings.Get("aiEndpoint") ?? "";
        CatalogText.Text = catalogInfo;
        ThemeBox.SelectionChanged += OnThemeChanged;
        CheckUpdatesBox.Checked += (_, _) => AppSettings.Set("checkUpdatesOnStart", true);
        CheckUpdatesBox.Unchecked += (_, _) => AppSettings.Set("checkUpdatesOnStart", false);
        WatchBox.Checked += (_, _) => AppSettings.Set("watchFolders", true);
        WatchBox.Unchecked += (_, _) => AppSettings.Set("watchFolders", false);
        AiBox.SelectionChanged += (_, _) =>
        {
            var tag = (AiBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "none";
            AppSettings.Set("aiProvider", tag);
            AiEndpointBox.IsEnabled = tag == "api";
        };
        AiEndpointBox.LostFocus += (_, _) =>
            AppSettings.Set("aiEndpoint", AiEndpointBox.Text.Trim());
        AiEndpointBox.IsEnabled =
            (AiBox.SelectedItem as ComboBoxItem)?.Tag as string == "api";
        XmpBox.Checked += (_, _) => AppSettings.Set("writeXmpSidecars", true);
        XmpBox.Unchecked += (_, _) => AppSettings.Set("writeXmpSidecars", false);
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
