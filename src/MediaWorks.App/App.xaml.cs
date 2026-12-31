using System.Windows;
using MediaWorks.App.ViewModels;
using MediaWorks.App.Views;
using MediaWorks.Services;
using MediaWorks.Services.Tasks;

namespace MediaWorks.App;

public partial class App : Application
{
    private TaskQueue? _queue;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _queue = new TaskQueue(workers: 2);
        var catalog = new CatalogService();
        var vm = new MainViewModel(catalog, _queue);

        var window = new MainWindow { DataContext = vm };
        vm.NewCatalogRequested += (_, _) =>
            new NewCatalogDialog(vm) { Owner = window }.ShowDialog();
        vm.ShowTasksRequested += (_, _) =>
            new TasksWindow(_queue) { Owner = window }.Show();
        vm.AboutRequested += (_, _) =>
            new AboutDialog { Owner = window }.ShowDialog();
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _queue?.Dispose();
        base.OnExit(e);
    }
}
