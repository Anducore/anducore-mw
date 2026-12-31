using System.Windows;

namespace MediaWorks.App.Views;

public partial class KeywordsDialog
{
    public string Keywords => KwBox.Text.Trim();

    public KeywordsDialog(IEnumerable<string> existing)
    {
        InitializeComponent();
        ExistingText.Text = string.Join(", ", existing.Take(60));
        KwBox.Focus();
    }

    private void OnCancel(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }
    private void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; Close(); }
}
