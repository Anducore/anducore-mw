using System.Windows;
using MediaWorks.Core.Entities;

using MediaWorks.App.Localization;

namespace MediaWorks.App.Views;

/// <summary>Gestión de campos de usuario: crear, listar y asignar valor a la selección.</summary>
public partial class FieldsDialog
{
    private readonly List<UserField> _fields;

    public UserField? SelectedField => List.SelectedItem as UserField;
    public string Value => ValueBox.Text.Trim();
    public bool ApplyRequested { get; private set; }
    public string? NewFieldName { get; private set; }

    public FieldsDialog(IEnumerable<UserField> fields, bool hasSelection)
    {
        _fields = fields.ToList();
        InitializeComponent();
        RefreshList();
        ApplyButton.IsEnabled = hasSelection;
    }

    private void RefreshList()
    {
        List.ItemsSource = null;
        List.ItemsSource = _fields;
        List.DisplayMemberPath = "Name";
    }

    private void OnNewClick(object s, RoutedEventArgs e)
    {
        var dlg = new RenameDialog("", Strings.Get("M_Novo_campo"), Strings.Get("M_Nome_do_campo"), Strings.Get("K_Criar")) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.NewName.Length > 0)
        {
            NewFieldName = dlg.NewName;
            DialogResult = true;
            Close();
        }
    }

    private void OnFieldSelected(object s, System.Windows.Controls.SelectionChangedEventArgs e) { }

    private void OnApplyClick(object s, RoutedEventArgs e)
    {
        if (SelectedField is null) return;
        ApplyRequested = true;
        DialogResult = true;
        Close();
    }

    private void OnCloseClick(object s, RoutedEventArgs e) => Close();
}
