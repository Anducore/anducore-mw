using System.Windows;

namespace MediaWorks.App.Views;

/// <summary>Diálogo genérico de "um campo de texto" (renomear, nova galeria...).</summary>
public partial class RenameDialog
{
    public string NewName => NameBox.Text.Trim();
    public string DialogTitle { get; }
    public string LabelText { get; }
    public string OkText { get; }

    public RenameDialog(string currentName, string title = "Renomear arquivo",
        string label = "Novo nome do arquivo:", string okText = "Renomear")
    {
        DialogTitle = title;
        LabelText = label;
        OkText = okText;
        InitializeComponent();
        DataContext = this;
        NameBox.Text = currentName;
        NameBox.SelectAll();
        NameBox.Focus();
    }

    private void OnCancel(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NewName)) return;
        DialogResult = true;
        Close();
    }
}
