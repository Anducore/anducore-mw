using System.Windows;
using MediaWorks.App.ViewModels;
using MediaWorks.App.Views;
using MediaWorks.Services;
using MediaWorks.Services.Tasks;

namespace MediaWorks.App;

public partial class App : Application
{
    private TaskQueue? _queue;

    public App()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Entry point explícito (App.xaml é Page, não ApplicationDefinition):
    /// o Velopack precisa rodar antes de qualquer UI para processar
    /// os args de instalação/atualização/atalhos.
    /// </summary>
    [System.STAThread]
    public static void Main()
    {
        Velopack.VelopackApp.Build().Run();
        var app = new App();
        app.DispatcherUnhandledException += (_, e)
            => WriteCrashLog(e.Exception, "dispatcher");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                WriteCrashLog(ex, "appdomain");
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            WriteCrashLog(e.Exception, "task");
            e.SetObserved();
        };
        app.Run();
    }

    /// <summary>
    /// Crash log local sempre ativo (diagnóstico). O envio à Anducore é opt-in
    /// (setting "crashReporting") e só ocorre quando houver endpoint público.
    /// </summary>
    private static void WriteCrashLog(Exception ex, string source)
    {
        try
        {
            var dir = System.IO.Path.Combine(
                MediaWorks.Core.AppPaths.DataDir, "logs");
            System.IO.Directory.CreateDirectory(dir);
            var ver = System.Reflection.Assembly.GetExecutingAssembly()
                .GetName().Version?.ToString() ?? "?";
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(dir,
                    $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.log"),
                $"MediaWorks {ver} | {Environment.OSVersion} | {source}\n" +
                $"{DateTime.Now:u}\n\n{ex}");
        }
        catch { /* última linha de defesa — nunca relançar */ }
    }

    /// <summary>Carrega plugins de &lt;DataDir&gt;/plugins; erros vão para logs/plugins.log.</summary>
    private static void LoadPlugins()
    {
        var logDir = System.IO.Path.Combine(
            MediaWorks.Core.AppPaths.DataDir, "logs");
        System.IO.Directory.CreateDirectory(logDir);
        var logPath = System.IO.Path.Combine(logDir, "plugins.log");
        void Log(string m) => System.IO.File.AppendAllText(logPath,
            $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {m}\n");
        try
        {
            new MediaWorks.Services.Plugins.PluginLoader(
                MediaWorks.Core.AppPaths.DataDir, Log).LoadAll();
        }
        catch (Exception ex) { Log($"[loader] {ex.Message}"); }
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length > 0)
        {
            var code = await Cli.CliRunner.RunAsync(e.Args);
            Shutdown(code);
            return;
        }
        Infrastructure.ThemeService.ApplySaved();
        Localization.LocalizationService.ApplySaved();
        Services.FormatFilter.Parse(Infrastructure.AppSettings.Get("disabledFormats"));
        Services.Thumbnails.FfmpegThumbnailService.FfmpegPath =
            Infrastructure.AppSettings.Get("ffmpegPath");
        if (int.TryParse(Infrastructure.AppSettings.Get("ffmpegSeek"), out var ffseek))
            Services.Thumbnails.FfmpegThumbnailService.SeekSeconds = ffseek;
        LoadPlugins();
        _queue = new TaskQueue(workers: 2);
        var catalog = new CatalogService();
        var vm = new MainViewModel(catalog, _queue);

        var window = new MainWindow { DataContext = vm };
        vm.NewCatalogRequested += (_, _) =>
            new NewCatalogDialog(vm) { Owner = window }.ShowDialog();
        vm.OpenCatalogRequested += (_, _) =>
            new NewCatalogDialog(vm, openMode: true) { Owner = window }.ShowDialog();
        vm.ManageCatalogsRequested += (_, _) =>
            new CatalogsDialog(vm) { Owner = window }.ShowDialog();
        vm.MigrateCatalogRequested += (_, _) =>
            new NewCatalogDialog(vm, forMigration: true) { Owner = window }.ShowDialog();
        vm.BatchRequested += (_, _) =>
        {
            var dlg = new Views.BatchDialog { Owner = window };
            dlg.PreviewProvider = vm.PreviewBatchAsync;
            if (dlg.ShowDialog() == true && dlg.Result is { } steps)
                vm.EnqueueBatch(steps);
        };
        vm.ShowTasksRequested += (_, _) =>
            new TasksWindow(_queue) { Owner = window }.Show();
        vm.AboutRequested += (_, _) =>
            new AboutDialog { Owner = window }.ShowDialog();
        vm.OptionsRequested += (_, _) =>
            new OptionsDialog(vm.CatalogInfo) { Owner = window }.ShowDialog();
        vm.RenameRequested += async (_, _) =>
        {
            if (vm.SelectedFile is null) return;
            var dlg = new RenameDialog(vm.SelectedFile.Name) { Owner = window };
            if (dlg.ShowDialog() == true)
                await vm.RenameSelectedAsync(dlg.NewName);
        };
        vm.OpenViewerRequested += (_, card) =>
        {
            var items = vm.ActiveTab?.Files.ToList() ?? [card];
            var viewer = new ViewerWindow(items, items.IndexOf(card),
                vm.OpenFileStreamAsync, vm.CropFileAsync) { Owner = window };
            viewer.Show();
        };
        vm.KeywordsRequested += async (_, _) =>
        {
            var existing = (await catalog.GetKeywordsAsync()).Select(k => k.Name);
            var dlg = new KeywordsDialog(existing) { Owner = window };
            if (dlg.ShowDialog() == true)
                await vm.AddKeywordsAsync(dlg.Keywords);
        };
        vm.AnnotationRequested += async (_, _) =>
        {
            if (vm.SelectedFile is null) return;
            var current = await vm.GetAnnotationAsync();
            var dlg = new AnnotationDialog(vm.SelectedFile.Name, current) { Owner = window };
            if (dlg.ShowDialog() == true)
                await vm.SetAnnotationAsync(dlg.Text);
        };
        vm.ConvertRequested += (_, _) =>
        {
            var dlg = new ConvertDialog { Owner = window };
            if (dlg.ShowDialog() == true)
                vm.EnqueueConvert(dlg.TargetExt, dlg.QualityValue);
        };
        vm.ResizeRequested += (_, _) =>
        {
            var dlg = new ResizeDialog { Owner = window };
            if (dlg.ShowDialog() == true)
                vm.EnqueueResize(dlg.TargetWidth, dlg.TargetHeight);
        };
        vm.WatermarkRequested += (_, _) =>
        {
            var text = Views.InputDialog.Show("Marca d'água",
                "Texto a aplicar no canto inferior direito:", "© Anducore", window);
            if (!string.IsNullOrWhiteSpace(text))
                vm.EnqueueWatermark(text, 0.6f);
        };
        vm.BatchRenameRequested += (_, _) =>
        {
            var dlg = new BatchRenameDialog(vm.SelectedFiles.Select(c => c.Name)) { Owner = window };
            if (dlg.ShowDialog() == true)
                vm.EnqueueBatchRename(dlg.Pattern, dlg.StartAt);
        };
        vm.SaveSearchRequested += async (_, _) =>
        {
            var dlg = new RenameDialog("", "Guardar búsqueda", "Nombre:", "Guardar") { Owner = window };
            if (dlg.ShowDialog() == true && dlg.NewName.Length > 0)
                await vm.SaveSearchAsync(dlg.NewName);
        };
        vm.FieldsRequested += async (_, _) =>
        {
            var fields = await vm.GetUserFieldsAsync();
            var dlg = new FieldsDialog(fields, vm.SelectedCount > 0) { Owner = window };
            if (dlg.ShowDialog() != true) return;
            if (dlg.NewFieldName is { } fname)
                await vm.CreateUserFieldAsync(fname);
            else if (dlg.ApplyRequested && dlg.SelectedField is { } uf)
                await vm.SetFieldValueAsync(uf.Id, dlg.Value);
        };
        vm.SlideshowRequested += (_, _) =>
        {
            if (vm.ActiveTab is not { } tab || tab.Files.Count == 0) return;
            var start = vm.SelectedFile is { } sel ? tab.Files.IndexOf(sel) : 0;
            var secs = int.TryParse(Infrastructure.AppSettings.Get("slideshowSeconds"),
                out var s4) ? s4 : 4;
            new SlideshowWindow(tab.Files.ToList(), Math.Max(0, start), secs,
                Infrastructure.AppSettings.Get("slideshowShuffle", false),
                vm.OpenFileStreamAsync).Show();
        };
        vm.GalleriesRequested += async (_, _) =>
        {
            var galleries = await vm.GetGalleriesAsync();
            var dlg = new GalleriesDialog(galleries, vm.SelectedCount > 0) { Owner = window };
            if (dlg.ShowDialog() != true) return;
            if (dlg.NewGalleryName is { } name)
                await vm.CreateGalleryAsync(name);
            else if (dlg.AddRequested && dlg.SelectedGallery is { } g)
                await vm.AddSelectionToGalleryAsync(g.Id);
            else if (dlg.OpenRequested && dlg.SelectedGallery is { } g2)
                await vm.SelectNodeAsync(new NavNode { Name = g2.Name, GalleryId = g2.Id });
        };
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (MainWindow?.DataContext is ViewModels.MainViewModel vm)
        {
            vm.StopWebAsync().GetAwaiter().GetResult();
            vm.EndSessionAsync().GetAwaiter().GetResult();
        }
        _queue?.Dispose();
        base.OnExit(e);
    }
}
