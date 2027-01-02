using System.IO;
using System.Windows;
using MediaWorks.App.ViewModels;
using MediaWorks.Services;

using MediaWorks.App.Localization;

namespace MediaWorks.App.Views;

public partial class NewCatalogDialog
{
    private readonly MainViewModel _vm;
    private readonly bool _forMigration;
    private readonly bool _openMode;

    public NewCatalogDialog(MainViewModel vm, bool forMigration = false, bool openMode = false)
    {
        _vm = vm;
        _forMigration = forMigration;
        _openMode = openMode;
        InitializeComponent();
        ProviderBox.ItemsSource = CatalogService.AvailableProviders;
        ProviderBox.SelectedIndex = 0;
        if (forMigration)
        {
            Title = Strings.Get("M_Migrar_catalogo");
            CreateBtn.Content = Strings.Get("M_Migrar");
        }
        else if (openMode)
        {
            Title = Strings.Get("K_Abrir_catalogo");
            HeaderText.Text = Strings.Get("K_Abrir_catalogo");
            CreateBtn.Content = Strings.Get("K_Abrir");
        }
    }

    private void OnProviderChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (ProviderBox.SelectedItem is CatalogService.CatalogProviderOption opt)
        {
            ConnBox.Text = opt.SampleConnection;
            BrowseBtn.Visibility = opt.Provider == MediaWorks.Data.CatalogProvider.Sqlite
                ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>SQLite: seletor de arquivo — monta "Data Source=&lt;path&gt;" internamente.</summary>
    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        // Abrir exige arquivo existente; criar aceita nome novo
        var fileName = _openMode
            ? OpenExisting() : SaveNew();
        if (fileName is null) return;
        // Dentro de DataDir grava relativo — portátil: acompanha o exe/pendrive
        var dataDir = MediaWorks.Core.AppPaths.DataDir;
        var rel = Path.GetRelativePath(dataDir, fileName);
        ConnBox.Text = rel.StartsWith("..")
            ? $"Data Source={fileName}"
            : $"Data Source={rel}";

        string? SaveNew()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = Strings.Get("M_Selecionar_arquivo_catalogo"),
                Filter = "MediaWorks (*.mwdb)|*.mwdb|SQLite (*.db;*.sqlite)|*.db;*.sqlite|Todos (*.*)|*.*",
                DefaultExt = ".mwdb",
                InitialDirectory = MediaWorks.Core.AppPaths.DataDir,
                OverwritePrompt = false,
            };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        }

        string? OpenExisting()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = Strings.Get("M_Selecionar_arquivo_catalogo"),
                Filter = "MediaWorks (*.mwdb)|*.mwdb|SQLite (*.db;*.sqlite)|*.db;*.sqlite|Todos (*.*)|*.*",
                InitialDirectory = MediaWorks.Core.AppPaths.DataDir,
            };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private async void OnCreate(object sender, RoutedEventArgs e)
    {
        if (ProviderBox.SelectedItem is not CatalogService.CatalogProviderOption opt) return;
        CreateBtn.IsEnabled = false;
        StatusText.Foreground = System.Windows.Media.Brushes.Gray;
        StatusText.Text = _forMigration
            ? string.Format(Strings.Get("M_Preparando_destino"), opt.Label)
            : string.Format(Strings.Get("M_Criando_em"), opt.Label);
        try
        {
            if (_forMigration)
            {
                await _vm.MigrateCatalogAsync(opt.Provider, ConnBox.Text.Trim());
                StatusText.Text = Strings.Get("M_Migracao_enfileirada");
            }
            else if (_openMode)
            {
                if (!await _vm.OpenCatalogAsync(
                        new MediaWorks.Data.CatalogOptions(opt.Provider, ConnBox.Text.Trim())))
                {
                    StatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;
                    StatusText.Text = Strings.Get("M_Falha_conectar_catalogo");
                    CreateBtn.IsEnabled = true;
                    return;
                }
            }
            else
            {
                await _vm.CreateCatalogAsync(opt.Provider, ConnBox.Text.Trim());
                StatusText.Text = Strings.Get("M_Catalogo_criado");
            }
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            StatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;
            StatusText.Text = string.Format(Strings.Get("M_Falha"), ex.Message);
            CreateBtn.IsEnabled = true;
        }
    }
}
