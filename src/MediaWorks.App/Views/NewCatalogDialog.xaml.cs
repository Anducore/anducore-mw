using System.Windows;
using MediaWorks.App.ViewModels;
using MediaWorks.Services;

namespace MediaWorks.App.Views;

public partial class NewCatalogDialog
{
    private readonly MainViewModel _vm;
    private readonly bool _forMigration;

    public NewCatalogDialog(MainViewModel vm, bool forMigration = false)
    {
        _vm = vm;
        _forMigration = forMigration;
        InitializeComponent();
        ProviderBox.ItemsSource = CatalogService.AvailableProviders;
        ProviderBox.SelectedIndex = 0;
        if (forMigration)
        {
            Title = "Migrar catálogo";
            CreateBtn.Content = "Migrar";
        }
    }

    private void OnProviderChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (ProviderBox.SelectedItem is CatalogService.CatalogProviderOption opt)
            ConnBox.Text = opt.SampleConnection;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private async void OnCreate(object sender, RoutedEventArgs e)
    {
        if (ProviderBox.SelectedItem is not CatalogService.CatalogProviderOption opt) return;
        CreateBtn.IsEnabled = false;
        StatusText.Foreground = System.Windows.Media.Brushes.Gray;
        StatusText.Text = _forMigration
            ? $"Preparando catálogo destino em {opt.Label}…"
            : $"Criando catálogo em {opt.Label}…";
        try
        {
            if (_forMigration)
            {
                await _vm.MigrateCatalogAsync(opt.Provider, ConnBox.Text.Trim());
                StatusText.Text = "Migração enfileirada — acompanhe em Tarefas.";
            }
            else
            {
                await _vm.CreateCatalogAsync(opt.Provider, ConnBox.Text.Trim());
                StatusText.Text = "Catálogo criado e aberto.";
            }
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            StatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;
            StatusText.Text = $"Falha: {ex.Message}";
            CreateBtn.IsEnabled = true;
        }
    }
}
