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
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeBox.SelectedItem is ComboBoxItem { Tag: string tag })
            ThemeService.Apply(tag == "light");
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
