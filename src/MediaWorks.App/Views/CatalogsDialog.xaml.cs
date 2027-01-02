using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MediaWorks.App.Localization;
using MediaWorks.App.ViewModels;
using MediaWorks.Data;
using MediaWorks.Services;

namespace MediaWorks.App.Views;

/// <summary>
/// Gerenciador de catálogos: lista os conhecidos (recentes), permite abrir,
/// criar novo, abrir outro, renomear e remover da lista.
/// Abrir/criar fecha esta janela — a UI volta ao estado recém-aberto.
/// </summary>
public partial class CatalogsDialog
{
    private readonly MainViewModel _vm;

    private sealed record Row(
        CatalogService.RecentCatalog Entry, string Label, string Detail, string CurrentMark)
    {
        public override string ToString() => Label + CurrentMark; // UIA/leitores de tela
    }

    public CatalogsDialog(MainViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        Reload();
    }

    private void Reload()
    {
        CatalogList.Items.Clear();
        foreach (var r in _vm.RecentCatalogs)
            CatalogList.Items.Add(new Row(
                r, r.Label, $"{r.Provider}: {r.ConnectionString}",
                _vm.IsCurrentCatalog(r) ? Strings.Get("K_Catalogo_atual") : ""));
        StatusText.Text = "";
    }

    private Row? Selected => CatalogList.SelectedItem as Row;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => NameBox.Text = Selected?.Label ?? "";

    private async Task OpenSelectedAsync()
    {
        if (Selected is not { } row) return;
        var ok = await _vm.OpenCatalogAsync(
            new CatalogOptions(row.Entry.Provider, row.Entry.ConnectionString));
        if (ok) { DialogResult = true; Close(); return; }
        StatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;
        StatusText.Text = Strings.Get("M_Falha_conectar_catalogo");
    }

    private async void OnOpenClick(object sender, RoutedEventArgs e)
        => await OpenSelectedAsync();

    private async void OnListDoubleClick(object sender, MouseButtonEventArgs e)
        => await OpenSelectedAsync();

    private void OnNewClick(object sender, RoutedEventArgs e)
    {
        if (new NewCatalogDialog(_vm) { Owner = this }.ShowDialog() == true)
        { DialogResult = true; Close(); }
    }

    private void OnOpenOtherClick(object sender, RoutedEventArgs e)
    {
        if (new NewCatalogDialog(_vm, openMode: true) { Owner = this }.ShowDialog() == true)
        { DialogResult = true; Close(); }
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        _vm.RemoveRecentCatalog(row.Entry);
        Reload();
    }

    private void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        _vm.RenameRecentCatalog(row.Entry, NameBox.Text);
        Reload();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
