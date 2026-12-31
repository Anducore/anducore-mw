using System.Windows;

namespace MediaWorks.App.Views;

/// <summary>Diálogo genérico de "um campo de texto" (renomear, nova galeria...).</summary>
public partial class RenameDialog
{
    public string NewName => NameBox.Text.Trim();
    public string DialogTitle { get; }
    public string LabelText { get; }
    public string OkText { get; }

    public RenameDialog(string currentName, string? title = null,
        string? label = null, string? okText = null)
    {
        DialogTitle = title ?? Localization.Strings.Get("M_Renomear_arquivo");
        LabelText = label ?? Localization.Strings.Get("M_Novo_nome_arquivo");
        OkText = okText ?? Localization.Strings.Get("K_Renomear");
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
