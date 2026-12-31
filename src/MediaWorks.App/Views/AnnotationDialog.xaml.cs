using System.Windows;

namespace MediaWorks.App.Views;

public partial class AnnotationDialog
{
    public string Text => TextBox.Text;

    public AnnotationDialog(string fileName, string current)
    {
        InitializeComponent();
        FileNameText.Text = fileName;
        TextBox.Text = current;
        TextBox.Focus();
    }

    private void OnCancel(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }
    private void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; Close(); }
}
