using System.Windows;

namespace MediaWorks.App.Views;

/// <summary>Prompt genérico de uma linha de texto.</summary>
public partial class InputDialog
{
    public InputDialog()
    {
        InitializeComponent();
        InputBox.Focus();
    }

    public string Value => InputBox.Text.Trim();

    /// <summary>Mostra o prompt; retorna o texto ou null se cancelado.</summary>
    public static string? Show(string title, string message, string defaultValue = "",
        Window? owner = null)
    {
        var dlg = new InputDialog { Title = title, Owner = owner };
        dlg.MessageText.Text = message;
        dlg.InputBox.Text = defaultValue;
        dlg.InputBox.SelectAll();
        return dlg.ShowDialog() == true ? dlg.Value : null;
    }

    private void OnOkClick(object sender, RoutedEventArgs e) => DialogResult = true;
    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
