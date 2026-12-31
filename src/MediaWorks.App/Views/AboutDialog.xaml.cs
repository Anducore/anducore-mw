using System.Windows;

using MediaWorks.App.Localization;

namespace MediaWorks.App.Views;

public partial class AboutDialog
{
    public AboutDialog()
    {
        InitializeComponent();
        var v = typeof(AboutDialog).Assembly.GetName().Version;
        VersionText.Text = string.Format(MediaWorks.App.Localization.Strings.Get("M_Versao"), v?.ToString(3) ?? "0.0.0");
    }

    private void OnOk(object sender, RoutedEventArgs e) => Close();
}
