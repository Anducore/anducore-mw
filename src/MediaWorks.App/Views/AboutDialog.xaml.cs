using System.Windows;

namespace MediaWorks.App.Views;

public partial class AboutDialog
{
    public AboutDialog()
    {
        InitializeComponent();
        var v = typeof(AboutDialog).Assembly.GetName().Version;
        VersionText.Text = $"Versão {v?.ToString(3) ?? "0.0.0"}-beta";
    }

    private void OnOk(object sender, RoutedEventArgs e) => Close();
}
