using System.Windows;
using MediaWorks.App.ViewModels;
using MediaWorks.Services;

namespace MediaWorks.App.Views;

public partial class NewCatalogDialog
{
    private readonly MainViewModel _vm;

    public NewCatalogDialog(MainViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        ProviderBox.ItemsSource = CatalogService.AvailableProviders;
        ProviderBox.SelectedIndex = 0;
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
        StatusText.Text = $"Criando catálogo em {opt.Label}…";
        try
        {
            await _vm.CreateCatalogAsync(opt.Provider, ConnBox.Text.Trim());
            StatusText.Text = "Catálogo criado e aberto.";
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            StatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;
            StatusText.Text = $"Falha ao criar catálogo: {ex.Message}";
            CreateBtn.IsEnabled = true;
        }
    }
}
