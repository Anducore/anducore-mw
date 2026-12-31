using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using MediaWorks.App.Infrastructure;
using MediaWorks.Core.Entities;
using MediaWorks.Core.Storage;
using MediaWorks.Core.Tasks;
using MediaWorks.Data;
using MediaWorks.Core.AI;
using MediaWorks.Services;
using MediaWorks.Services.Ai;
using MediaWorks.Services.Ai.Onnx;
using MediaWorks.Services.Import;
using MediaWorks.Services.Migration;
using MediaWorks.Services.Scanning;
using MediaWorks.Services.Updates;
using TaskStatus = MediaWorks.Core.Entities.TaskStatus;

namespace MediaWorks.App.ViewModels;

public class MainViewModel : ObservableObject
{
    private readonly CatalogService _catalog;
    private readonly ITaskQueue _queue;
    private readonly UpdateService _updates = new();
    private string? _sessionId;
    private System.Windows.Threading.DispatcherTimer? _heartbeat;
    private string _sessionsText = "";
    private Dictionary<long, int> _folderCounts = [];
    private ReleaseInfo? _update;
    private FileCard? _selectedFile;
    private Infrastructure.WatchFolderService? _watchers;
    private readonly List<NavNode> _back = new();
    private readonly List<NavNode> _forward = new();
    private NavNode? _currentNode;
    private TabViewModel? _activeTab;
    private string _statusLeft = "";
    private string _catalogStatus = "Sem catálogo";
    private int _selectedCount;

    public MainViewModel(CatalogService catalog, ITaskQueue queue)
    {
        _catalog = catalog;
        _queue = queue;

        ScanFolderCommand = new RelayCommand(_ => ScanFolder(), _ => _catalog.IsOpen);
        ImportThumbsPlusCommand = new RelayCommand(_ => ImportThumbsPlus(), _ => _catalog.IsOpen);
        AiTagCommand = new RelayCommand(_ => EnqueueAiTags(), _ => _catalog.IsOpen);
        MigrateCatalogCommand = new RelayCommand(
            _ => MigrateCatalogRequested?.Invoke(this, EventArgs.Empty),
            _ => _catalog.IsOpen);
        BatchCommand = new RelayCommand(
            _ => BatchRequested?.Invoke(this, EventArgs.Empty),
            _ => _catalog.IsOpen);
        AiEmbedCommand = new RelayCommand(_ => EnqueueAiEmbeddings(), _ => _catalog.IsOpen);
        AiNsfwCommand = new RelayCommand(_ => EnqueueAiNsfw(), _ => _catalog.IsOpen);
        AiFacesCommand = new RelayCommand(_ => EnqueueAiFaces(), _ => _catalog.IsOpen);
        SemanticSearchCommand = new RelayCommand(async _ => await SemanticSearchUiAsync(),
            _ => _catalog.IsOpen);
        NewCatalogCommand = new RelayCommand(p => NewCatalogRequested?.Invoke(this, EventArgs.Empty));
        OpenCatalogCommand = new RelayCommand(p => NewCatalogRequested?.Invoke(this, EventArgs.Empty));
        ShowTasksCommand = new RelayCommand(_ => ShowTasksRequested?.Invoke(this, EventArgs.Empty));
        AboutCommand = new RelayCommand(_ => AboutRequested?.Invoke(this, EventArgs.Empty));
        OptionsCommand = new RelayCommand(_ => OptionsRequested?.Invoke(this, EventArgs.Empty));
        CheckUpdatesCommand = new RelayCommand(async _ => await CheckUpdatesAsync(true));
        OpenUpdateCommand = new RelayCommand(async _ =>
        {
            if (_update is null) return;
            if (await Infrastructure.VelopackUpdater.TryApplyAsync(_update.IsPrerelease))
                return; // aplicando — app reinicia
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                _update.PageUrl) { UseShellExecute = true });
        });
        CloseTabCommand = new RelayCommand(p => CloseTab(p as TabViewModel));
        RenameFileCommand = new RelayCommand(_ => RenameRequested?.Invoke(this, EventArgs.Empty),
            _ => SelectedFile is not null && _catalog.IsOpen);
        DeleteFilesCommand = new RelayCommand(async _ => await DeleteSelectedAsync(),
            _ => SelectedCount > 0 && _catalog.IsOpen);
        OpenViewerCommand = new RelayCommand(p =>
        {
            var card = p as FileCard ?? SelectedFile;
            if (card is not null)
                OpenViewerRequested?.Invoke(this, card);
        }, _ => SelectedFile is not null || _catalog.IsOpen);
        CopyFilesCommand = new RelayCommand(async _ => await TransferSelectedAsync(move: false),
            _ => SelectedCount > 0 && _catalog.IsOpen);
        MoveFilesCommand = new RelayCommand(async _ => await TransferSelectedAsync(move: true),
            _ => SelectedCount > 0 && _catalog.IsOpen);
        SetRatingCommand = new RelayCommand(async p => await SetRatingAsync(p));
        SearchCommand = new RelayCommand(async _ => await SearchAsync(),
            _ => _catalog.IsOpen && !string.IsNullOrWhiteSpace(SearchText));
        SaveSearchCommand = new RelayCommand(_ => SaveSearchRequested?.Invoke(this, EventArgs.Empty),
            _ => _catalog.IsOpen && !string.IsNullOrWhiteSpace(SearchText));
        FieldsCommand = new RelayCommand(_ => FieldsRequested?.Invoke(this, EventArgs.Empty),
            _ => _catalog.IsOpen);
        KeywordsCommand = new RelayCommand(_ => KeywordsRequested?.Invoke(this, EventArgs.Empty),
            _ => SelectedCount > 0 && _catalog.IsOpen);
        AnnotationCommand = new RelayCommand(_ => AnnotationRequested?.Invoke(this, EventArgs.Empty),
            _ => SelectedFile is not null && _catalog.IsOpen);
        GalleriesCommand = new RelayCommand(_ => GalleriesRequested?.Invoke(this, EventArgs.Empty),
            _ => _catalog.IsOpen);
        SetColorLabelCommand = new RelayCommand(async p => await SetColorLabelAsync(p));
        SetFlagCommand = new RelayCommand(async p => await SetFlagAsync(p));
        DuplicatesCommand = new RelayCommand(async _ => await FindDuplicatesAsync(),
            _ => _catalog.IsOpen);
        SlideshowCommand = new RelayCommand(_ => SlideshowRequested?.Invoke(this, EventArgs.Empty),
            _ => ActiveTab?.Files.Count > 0);
        ExportGalleryCommand = new RelayCommand(_ => ExportWebGallery(),
            _ => _catalog.IsOpen && ActiveTab is { Files.Count: > 0 });
        SimilarCommand = new RelayCommand(async _ => await FindSimilar(),
            _ => SelectedFile is not null && _catalog.IsOpen);
        SimilarColorCommand = new RelayCommand(async _ => await FindSimilarByColor(),
            _ => SelectedFile is not null && _catalog.IsOpen);
        FilterCommand = new RelayCommand(p => EnqueueFilter(p as string),
            _ => _catalog.IsOpen && SelectedCount > 0);
        CopyPathCommand = new RelayCommand(_ =>
        {
            if (SelectedFile is null) return;
            Clipboard.SetText(FileOpsService.AbsolutePath(SelectedFile.Item));
            StatusLeft = "Caminho copiado";
        }, _ => SelectedFile is not null);
        CleanupMissingCommand = new RelayCommand(_ => EnqueueCleanupMissing(),
            _ => _catalog.IsOpen);
        NavRescanCommand = new RelayCommand(async p => await RescanNodeAsync(p as NavNode));
        NavRemoveCommand = new RelayCommand(async p => await RemoveNodeAsync(p as NavNode));
        MapCommand = new RelayCommand(async _ => await OpenMapAsync(),
            _ => _catalog.IsOpen);
        OpenInMapCommand = new RelayCommand(_ =>
        {
            if (SelectedFile?.Gps is not { } g) return;
            var lat = g.Lat.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var lon = g.Lon.ToString(System.Globalization.CultureInfo.InvariantCulture);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = $"https://www.openstreetmap.org/?mlat={lat}&mlon={lon}#map=15/{lat}/{lon}",
                UseShellExecute = true
            });
        }, _ => SelectedFile?.Gps is not null);
        SetWallpaperCommand = new RelayCommand(async _ => await SetWallpaperAsync(),
            _ => SelectedFile is not null);
        PropertiesCommand = new RelayCommand(_ =>
        {
            if (SelectedFile is null) return;
            new Views.PropertiesDialog(SelectedFile)
            { Owner = Application.Current.MainWindow }.ShowDialog();
        }, _ => SelectedFile is not null);
        CaptureScreenCommand = new RelayCommand(async _ => await CaptureScreenAsync(),
            _ => _catalog.IsOpen && ActiveTab?.FolderId is not null);
        AcquireScannerCommand = new RelayCommand(async _ => await AcquireScannerAsync(),
            _ => _catalog.IsOpen && ActiveTab?.FolderId is not null);
        RemoveFromGalleryCommand = new RelayCommand(async _ => await RemoveFromGallery(),
            _ => _catalog.IsOpen && ActiveTab?.GalleryId is not null && SelectedCount > 0);
        RemoteScanCommand = new RelayCommand(async _ => await RemoteScanAsync(),
            _ => _catalog.IsOpen);
        RegenThumbsCommand = new RelayCommand(_ => RegenThumbs(),
            _ => _catalog.IsOpen && SelectedFiles.Count > 0);
        AdvancedSearchCommand = new RelayCommand(async _ => await AdvancedSearchAsync(),
            _ => _catalog.IsOpen);
        ExportCatalogCommand = new RelayCommand(async _ => await ExportCatalogAsync(),
            _ => _catalog.IsOpen);
        NewSmartGalleryCommand = new RelayCommand(async _ => await NewSmartGalleryAsync());
        SaveAsGalleryCommand = new RelayCommand(async _ => await SaveAsGallery(),
            _ => _catalog.IsOpen && ActiveTab is { Files.Count: > 0 });
        InvertSelectionCommand = new RelayCommand(
            _ => InvertSelectionRequested?.Invoke(this, EventArgs.Empty),
            _ => _catalog.IsOpen && ActiveTab is { Files.Count: > 0 });
        KindFilterCommand = new RelayCommand(p =>
        {
            if (ActiveTab is null) return;
            var tag = p?.ToString() ?? "";
            ActiveTab.KindFilter = tag.Length == 0 ? null : Enum.Parse<FileKind>(tag);
        });
        PasteImageCommand = new RelayCommand(async _ => await PasteClipboardImageAsync(),
            _ => _catalog.IsOpen && ActiveTab?.FolderId is not null);
        GoBackCommand = new RelayCommand(async _ => await GoAsync(_back, _forward),
            _ => _back.Count > 0);
        GoForwardCommand = new RelayCommand(async _ => await GoAsync(_forward, _back),
            _ => _forward.Count > 0);
        GoUpCommand = new RelayCommand(async _ => await GoUpAsync(),
            _ => _catalog.IsOpen);
        RegenerateThumbsCommand = new RelayCommand(_ => EnqueueRegenerateThumbs(),
            _ => _catalog.IsOpen && ActiveTab is { Files.Count: > 0 });
        PrintCommand = new RelayCommand(_ => PrintActiveTab(),
            _ => _catalog.IsOpen && ActiveTab is { Files.Count: > 0 });
        PrintCommand = new RelayCommand(_ => PrintActiveTab(),
            _ => _catalog.IsOpen && ActiveTab is { Files.Count: > 0 });
        RefreshTabCommand = new RelayCommand(async _ => await RefreshActiveTab(),
            _ => _catalog.IsOpen && ActiveTab is not null);
        CloseCatalogCommand = new RelayCommand(async _ => await CloseCatalog(),
            _ => _catalog.IsOpen);
        OpenInExplorerCommand = new RelayCommand(p =>
        {
            if (p is FileCard c && _catalog.IsOpen)
                System.Diagnostics.Process.Start("explorer.exe",
                    $"/select,\"{FileOpsService.AbsolutePath(c.Item)}\"");
        }, p => p is FileCard || SelectedFile is not null);
        OpenRecentCatalogCommand = new RelayCommand(async p =>
            {
                if (p is CatalogService.RecentCatalog r)
                    await OpenCatalogAsync(new CatalogOptions(r.Provider, r.ConnectionString));
            }, _ => true);
        RotateCommand = new RelayCommand(p => EnqueueRotate(p),
            _ => SelectedCount > 0 && _catalog.IsOpen);
        ConvertFormatCommand = new RelayCommand(_ => ConvertRequested?.Invoke(this, EventArgs.Empty),
            _ => SelectedCount > 0 && _catalog.IsOpen);
        ResizeCommand = new RelayCommand(_ => ResizeRequested?.Invoke(this, EventArgs.Empty),
            _ => SelectedCount > 0 && _catalog.IsOpen);
        BatchRenameCommand = new RelayCommand(_ => BatchRenameRequested?.Invoke(this, EventArgs.Empty),
            _ => SelectedCount > 0 && _catalog.IsOpen);
        WatermarkCommand = new RelayCommand(_ => WatermarkRequested?.Invoke(this, EventArgs.Empty),
            _ => SelectedCount > 0 && _catalog.IsOpen);

        _queue.Changed += (_, _) => Application.Current.Dispatcher.Invoke(RefreshTasks);
        RefreshTasks();
        _ = InitAsync();
    }

    public event EventHandler? NewCatalogRequested;
    public event EventHandler? MigrateCatalogRequested;
    public event EventHandler? BatchRequested;
    public event EventHandler? ShowTasksRequested;
    public event EventHandler? AboutRequested;
    public event EventHandler? RenameRequested;
    public event EventHandler<FileCard>? OpenViewerRequested;
    public event EventHandler? KeywordsRequested;
    public event EventHandler? AnnotationRequested;
    public event EventHandler? GalleriesRequested;
    public event EventHandler? SlideshowRequested;
    public event EventHandler? InvertSelectionRequested;
    public event EventHandler? OptionsRequested;
    public event EventHandler? ConvertRequested;
    public event EventHandler? WatermarkRequested;
    public event EventHandler? ResizeRequested;
    public event EventHandler? BatchRenameRequested;
    public event EventHandler? SaveSearchRequested;
    public event EventHandler? FieldsRequested;

    public ObservableCollection<NavNode> NavRoot { get; } = new();
    public ObservableCollection<TabViewModel> Tabs { get; } = new();
    public ObservableCollection<TaskItem> RunningTasks { get; } = new();

    public RelayCommand ScanFolderCommand { get; }
    public RelayCommand ImportThumbsPlusCommand { get; }
    public RelayCommand AiTagCommand { get; }
    public RelayCommand AiEmbedCommand { get; }
    public RelayCommand AiNsfwCommand { get; }
    public RelayCommand AiFacesCommand { get; }
    public RelayCommand SemanticSearchCommand { get; }
    public RelayCommand MigrateCatalogCommand { get; }
    public RelayCommand BatchCommand { get; }
    public RelayCommand NewCatalogCommand { get; }
    public RelayCommand OpenCatalogCommand { get; }
    public RelayCommand ShowTasksCommand { get; }
    public RelayCommand AboutCommand { get; }
    public RelayCommand CheckUpdatesCommand { get; }
    public RelayCommand OpenUpdateCommand { get; }
    public RelayCommand CloseTabCommand { get; }
    public RelayCommand RenameFileCommand { get; }
    public RelayCommand DeleteFilesCommand { get; }
    public RelayCommand OpenViewerCommand { get; }
    public RelayCommand CopyFilesCommand { get; }
    public RelayCommand MoveFilesCommand { get; }
    public RelayCommand SetRatingCommand { get; }
    public RelayCommand SearchCommand { get; }
    public RelayCommand SaveSearchCommand { get; }
    public RelayCommand FieldsCommand { get; }
    public RelayCommand KeywordsCommand { get; }
    public RelayCommand AnnotationCommand { get; }
    public RelayCommand GalleriesCommand { get; }
    public RelayCommand SetColorLabelCommand { get; }
    public RelayCommand SetFlagCommand { get; }
    public RelayCommand DuplicatesCommand { get; }
    public RelayCommand SlideshowCommand { get; }
    public RelayCommand ExportGalleryCommand { get; }
    public RelayCommand CaptureScreenCommand { get; }
    public RelayCommand AcquireScannerCommand { get; }
    public RelayCommand SimilarCommand { get; }
    public RelayCommand SimilarColorCommand { get; }
    public RelayCommand FilterCommand { get; }
    public RelayCommand CopyPathCommand { get; }
    public RelayCommand CleanupMissingCommand { get; }
    public RelayCommand NavRescanCommand { get; }
    public RelayCommand NavRemoveCommand { get; }
    public RelayCommand MapCommand { get; }
    public RelayCommand OpenInMapCommand { get; }
    public RelayCommand SetWallpaperCommand { get; }
    public RelayCommand PropertiesCommand { get; }
    public RelayCommand RemoveFromGalleryCommand { get; }
    public RelayCommand RemoteScanCommand { get; }
    public RelayCommand RegenThumbsCommand { get; }
    public RelayCommand AdvancedSearchCommand { get; }
    public RelayCommand ExportCatalogCommand { get; }
    public RelayCommand NewSmartGalleryCommand { get; }
    public RelayCommand SaveAsGalleryCommand { get; }
    public RelayCommand InvertSelectionCommand { get; }
    public RelayCommand PrintCommand { get; }
    public RelayCommand KindFilterCommand { get; }
    public RelayCommand PasteImageCommand { get; }
    public RelayCommand GoBackCommand { get; }
    public RelayCommand GoForwardCommand { get; }
    public RelayCommand GoUpCommand { get; }
    public RelayCommand RegenerateThumbsCommand { get; }
    public RelayCommand RefreshTabCommand { get; }
    public RelayCommand CloseCatalogCommand { get; }
    public RelayCommand OpenInExplorerCommand { get; }
    public RelayCommand OptionsCommand { get; }
    public RelayCommand OpenRecentCatalogCommand { get; }
    public ObservableCollection<CatalogService.RecentCatalog> RecentCatalogs { get; } = new();
    public RelayCommand RotateCommand { get; }
    public RelayCommand ConvertFormatCommand { get; }
    public RelayCommand ResizeCommand { get; }
    public RelayCommand WatermarkCommand { get; }
    public RelayCommand BatchRenameCommand { get; }

    /// <summary>Ordenação do grid.</summary>
    public string SortMode
    {
        get => _sortMode;
        set
        {
            if (Set(ref _sortMode, value))
            {
                Infrastructure.AppSettings.Set("sortMode", value);
                ApplySort();
            }
        }
    }
    private string _sortMode = Infrastructure.AppSettings.Get("sortMode") ?? "Nome";

    /// <summary>Cards selecionados no grid (mantido pelo code-behind).</summary>
    public List<FileCard> SelectedFiles { get; set; } = new();

    /// <summary>Largura dos cards do grid (slider de zoom).</summary>
    public double ThumbSize
    {
        get => _thumbSize;
        set
        {
            if (Set(ref _thumbSize, value))
                Infrastructure.AppSettings.Set("thumbSize",
                    value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
    private double _thumbSize =
        double.TryParse(Infrastructure.AppSettings.Get("thumbSize"),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var _ts)
            ? Math.Clamp(_ts, 60, 320) : 160;

    public FileCard? SelectedFile
    {
        get => _selectedFile;
        set
        {
            if (Set(ref _selectedFile, value))
                _ = LoadSelectedFieldValuesAsync();
        }
    }

    /// <summary>Campos de usuario del archivo seleccionado ("campo: valor" por línea).</summary>
    public string SelectedFieldValues
    {
        get => _selectedFieldValues;
        private set => Set(ref _selectedFieldValues, value);
    }
    private string _selectedFieldValues = "";

    private async Task LoadSelectedFieldValuesAsync()
    {
        var f = _selectedFile;
        if (f is null || !_catalog.IsOpen) { SelectedFieldValues = ""; return; }
        var vals = await _catalog.GetFileFieldValuesAsync(f.Item.Id);
        if (f != _selectedFile) return; // selección cambió mientras cargaba
        SelectedFieldValues = string.Join("\n",
            vals.Select(v => $"{v.Field}: {v.Value ?? "—"}"));
    }

    public TabViewModel? ActiveTab
    {
        get => _activeTab;
        set
        {
            if (Set(ref _activeTab, value))
                UpdateStatus();
        }
    }

    public string StatusLeft { get => _statusLeft; private set => Set(ref _statusLeft, value); }
    public string CatalogStatus { get => _catalogStatus; private set => Set(ref _catalogStatus, value); }
    public int SelectedCount
    {
        get => _selectedCount;
        set { if (Set(ref _selectedCount, value)) UpdateStatus(); }
    }

    public ReleaseInfo? Update
    {
        get => _update;
        private set { if (Set(ref _update, value)) Raise(nameof(HasUpdate)); }
    }
    public bool HasUpdate => Update is not null;

    /// <summary>Texto da status bar: instâncias conectadas ao catálogo.</summary>
    public string SessionsText
    {
        get => _sessionsText;
        private set => Set(ref _sessionsText, value);
    }

    public string TasksSummary => RunningTasks.Count == 0
        ? "Nenhuma tarefa em execução"
        : $"{RunningTasks.Count} tarefa(s) em execução ▸";

    public bool CatalogIsOpen => _catalog.IsOpen;
    public string CatalogInfo => _catalog.Options is { } o
        ? $"Catálogo: {o.Provider} — {o.ConnectionString}"
        : "Nenhum catálogo aberto.";

    private async Task InitAsync()
    {
        if (_catalog.Options is not null && await _catalog.OpenAsync(_catalog.Options))
        {
            await LoadNavAsync();
            CatalogStatus = $"{_catalog.Options.Provider} · conectado";
        }
        else
        {
            BuildEmptyNav();
            CatalogStatus = "Sem catálogo — crie ou abra um catálogo em Arquivo";
        }
        RefreshRecentCatalogs();
        ScanFolderCommand.RaiseCanExecuteChanged();
        if (Infrastructure.AppSettings.Get("checkUpdatesOnStart", true))
            _ = CheckUpdatesAsync(false);
    }

    private void BuildEmptyNav()
    {
        NavRoot.Clear();
        NavRoot.Add(new NavNode { Name = "Este PC", Icon = "🖥", Children = { new NavNode { Name = "(sem catálogo)" } } });
    }

    /// <summary>Sincroniza os watchers de pasta com os volumes locais do catálogo.</summary>
    private async Task SyncWatchersAsync()
    {
        if (!Infrastructure.AppSettings.Get("watchFolders", true))
        {
            _watchers?.Sync([]);
            return;
        }
        _watchers ??= new Infrastructure.WatchFolderService(EnqueueRescan);
        var volumes = await _catalog.GetVolumesAsync();
        _watchers.Sync(volumes);
    }

    /// <summary>Re-digitaliza um volume em background (usado pelo watcher).</summary>
    private async Task EnqueueRescan(string rootPath)
    {
        if (!_catalog.IsOpen) return;
        var scan = new ScanService(_catalog.Options!);
        var vol = await _catalog.GetVolumeByRootAsync(rootPath);
        var storage = vol is null ? _catalog.LocalStorage
            : await _catalog.StorageForAsync(vol) ?? _catalog.LocalStorage;
        var scanTask = scan.EnqueueScan(_queue, storage, rootPath);
        _queue.Enqueue("Gerar thumbnails", TaskKind.Thumbnails, 0, async (t, ct) =>
        {
            while (scanTask.Status is TaskStatus.Queued or TaskStatus.Running)
                await Task.Delay(500, ct);
            if (scanTask.Status == TaskStatus.Completed)
            {
                await scan.GenerateMissingAsync(storage, t, ct, _catalog.StorageForAsync);
                await Application.Current.Dispatcher.InvokeAsync(async () =>
                {
                    await LoadNavAsync();
                    await RefreshActiveTab();
                });
            }
        });
        StatusLeft = $"Mudanças detectadas — re-digitalizando {rootPath}";
    }

    /// <summary>Recarrega a árvore de navegação a partir do catálogo.</summary>
    public async Task LoadNavAsync()
    {
        NavRoot.Clear();
        if (!_catalog.IsOpen) { BuildEmptyNav(); return; }

        var volumes = await _catalog.GetVolumesAsync();
        _folderCounts = await _catalog.GetFolderCountsAsync();
        var estePc = new NavNode { Name = "Este PC", Icon = "🖥" };
        var nuvem = new NavNode { Name = "Nuvem / rede", Icon = "☁" };
        foreach (var v in volumes)
        {
            var online = v.Kind != VolumeKind.Local || Directory.Exists(v.RootPath);
            var node = new NavNode
            {
                Name = online ? v.Label : $"{v.Label} (offline)",
                Icon = !online ? "📴" : v.Kind == VolumeKind.Local ? "💽" : "☁",
                VolumeId = v.Id,
                IsLazy = true,
            };
            foreach (var f in v.Folders)
                node.Children.Add(FolderNode(f));
            if (node.Children.Count == 0 && v.Folders.Count == 0)
                node.Children.Add(new NavNode { Name = "(vazio)" });
            (v.Kind is VolumeKind.Local or VolumeKind.Removable or VolumeKind.Offline
                ? estePc : nuvem).Children.Add(node);
        }
        if (estePc.Children.Count == 0)
            estePc.Children.Add(new NavNode { Name = "(nenhum volume — digitalize uma pasta)" });
        NavRoot.Add(estePc);

        if (nuvem.Children.Count == 0)
            nuvem.Children.Add(new NavNode { Name = "(FTP/SFTP — Arquivo ▸ Digitalizar pasta remota)" });
        NavRoot.Add(nuvem);

        var galleries = await _catalog.GetGalleriesAsync();
        var galNode = new NavNode { Name = "Galerias", Icon = "🖼" };
        foreach (var g in galleries)
            galNode.Children.Add(new NavNode
            {
                Name = g.Name, Icon = g.RuleJson is null ? "🖼" : "⚡", GalleryId = g.Id
            });
        if (galNode.Children.Count == 0)
            galNode.Children.Add(new NavNode { Name = "(nenhuma — Organizar ▸ Galerias…)" });

                var keywords = await _catalog.GetKeywordsAsync();
        var kwNode = new NavNode { Name = "Keywords", Icon = "🏷" };
        foreach (var k in keywords)
            kwNode.Children.Add(new NavNode
            { Name = k.Name, Icon = "🏷", Special = $"kw:{k.Name}" });
        if (kwNode.Children.Count == 0)
            kwNode.Children.Add(new NavNode { Name = "(ninguna)" });

        var searches = await _catalog.GetSavedSearchesAsync();
        var searchNode = new NavNode { Name = "Búsquedas", Icon = "🔎" };
        foreach (var s in searches)
            searchNode.Children.Add(new NavNode
            { Name = s.Name, Icon = "🔎", Special = $"search:{s.Id}" });
        if (searchNode.Children.Count == 0)
            searchNode.Children.Add(new NavNode { Name = "(guarda una búsqueda)" });

        var org = new NavNode { Name = "Organização", Icon = "🗂", Children =
        {
            kwNode,
            new NavNode { Name = "Favoritas", Icon = "★", Special = "favorites" },
            galNode,
            searchNode,
            new NavNode { Name = "Timeline", Icon = "🗓", IsLazy = true, Special = "timeline",
                Children = { new NavNode { Name = "…" } } },
            new NavNode { Name = "Mapa", Icon = "🗺", Special = "map" },
            new NavNode { Name = "Rostos", Icon = "☺", Special = "faces" },
        } };
        NavRoot.Add(org);
        _ = SyncWatchersAsync();
    }

    private NavNode FolderNode(CatalogFolder f) => new()
    {
        Name = f.Name,
        Icon = "📁",
        FolderId = f.Id,
        Count = _folderCounts.TryGetValue(f.Id, out var c) && c > 0 ? (long)c : null,
        IsLazy = true,
        Children = { new NavNode { Name = "…" } }
    };

    /// <summary>Expansão lazy: carrega subpastas do catálogo.</summary>
    public async Task ExpandNodeAsync(NavNode node)
    {
        if (!node.IsLazy || !_catalog.IsOpen) return;
        node.IsLazy = false;
        node.Children.Clear();
        if (node.Special == "timeline")
        {
            var years = await _catalog.GetTimelineYearsAsync();
            foreach (var (y, c) in years.OrderByDescending(t => t.Year))
                node.Children.Add(new NavNode
                { Name = $"{y} ({c})", Icon = "🗓", Special = $"year:{y}" });
            if (node.Children.Count == 0)
                node.Children.Add(new NavNode { Name = "(vazio)" });
        }
        else if (node.FolderId is long fid)
        {
            var children = await _catalog.GetChildFoldersAsync(fid);
            foreach (var c in children) node.Children.Add(FolderNode(c));
            if (node.Children.Count == 0)
                node.Children.Add(new NavNode { Name = "(vazio)" });
        }
        else if (node.VolumeId is not null)
        {
            // raízes do volume já carregadas
        }
    }

    /// <summary>Seleção na árvore: abre/ativa aba com os arquivos da pasta.</summary>
    /// <summary>Navega para um nó da árvore (registra histórico voltar/avançar).</summary>
    public async Task SelectNodeAsync(NavNode node)
    {
        if (!_catalog.IsOpen) return;
        if (_currentNode is not null && !ReferenceEquals(_currentNode, node))
        {
            _back.Add(_currentNode);
            _forward.Clear();
            GoBackCommand.RaiseCanExecuteChanged();
            GoForwardCommand.RaiseCanExecuteChanged();
        }
        await OpenNodeAsync(node);
    }

    private async Task GoAsync(List<NavNode> from, List<NavNode> to)
    {
        if (from.Count == 0) return;
        var node = from[^1];
        from.RemoveAt(from.Count - 1);
        if (_currentNode is not null) to.Add(_currentNode);
        await OpenNodeAsync(node);
        GoBackCommand.RaiseCanExecuteChanged();
        GoForwardCommand.RaiseCanExecuteChanged();
    }

    private async Task GoUpAsync()
    {
        var folderId = _currentNode?.FolderId ?? ActiveTab?.FolderId;
        if (folderId is null) return;
        var folder = await _catalog.GetFolderAsync(folderId.Value);
        if (folder?.ParentFolderId is not long parentId) return;
        var node = FindNodeByFolderId(parentId);
        if (node is not null) await SelectNodeAsync(node);
    }

    private NavNode? FindNodeByFolderId(long folderId)
    {
        NavNode? Find(NavNode n)
        {
            if (n.FolderId == folderId) return n;
            foreach (var c in n.Children)
                if (Find(c) is { } f) return f;
            return null;
        }
        foreach (var n in NavRoot)
            if (Find(n) is { } f) return f;
        return null;
    }

    private async Task OpenNodeAsync(NavNode node)
    {
        _currentNode = node;
        if (!_catalog.IsOpen) return;
        if (node.Special?.StartsWith("kw:") == true)
        {
            var tab = new TabViewModel { Title = $"🏷 {node.Special[3..]}" };
            Tabs.Add(tab);
            var kwFiles = await _catalog.GetFilesByKeywordAsync(node.Special[3..]);
            foreach (var f in kwFiles) tab.AddFile(f);
            ActiveTab = tab;
            return;
        }
        if (node.Special?.StartsWith("search:") == true &&
            long.TryParse(node.Special[7..], out var searchId))
        {
            await RunSavedSearchAsync(searchId);
            return;
        }
        if (node.Special?.StartsWith("year:") == true &&
            int.TryParse(node.Special[5..], out var year))
        {
            var tab = new TabViewModel { Title = $"🗓 {year}" };
            Tabs.Add(tab);
            var yearFiles = await _catalog.GetFilesByYearAsync(year);
            foreach (var f in yearFiles) tab.AddFile(f);
            ActiveTab = tab;
            return;
        }
        if (node.Special == "map")
        {
            await OpenMapAsync();
            return;
        }
        if (node.Special == "favorites")
        {
            var tab = new TabViewModel { Title = "★ Favoritas" };
            Tabs.Add(tab);
            var favs = await _catalog.GetFavoritesAsync();
            foreach (var f in favs) tab.AddFile(f);
            ActiveTab = tab;
            return;
        }
        if (node.Special == "faces")
        {
            var tab = new TabViewModel { Title = "☺ Rostos" };
            Tabs.Add(tab);
            var ff = await _catalog.GetFilesWithFacesAsync();
            foreach (var f in ff) tab.AddFile(f);
            ActiveTab = tab;
            return;
        }
        if (node.GalleryId is long gid)
        {
            var tab = new TabViewModel { Title = $"🖼 {node.Name}", GalleryId = gid };
            Tabs.Add(tab);
            var gfiles = await _catalog.GetGalleryFilesAsync(gid);
            foreach (var f in gfiles) tab.AddFile(f);
            ActiveTab = tab;
            return;
        }
        if (node.FolderId is not long fid) return;
        if (!await EnsureVolumeOnlineAsync(fid)) return;
        var tab2 = Tabs.FirstOrDefault(t => t.FolderId == fid);
        if (tab2 is null)
        {
            tab2 = new TabViewModel { Title = node.Name, FolderId = fid };
            Tabs.Add(tab2);
            var files = await _catalog.GetFilesAsync(fid);
            foreach (var f in files)
                tab2.AddFile(f);
        }
        ActiveTab = tab2;
    }

    /// <summary>
    /// Verifica se o volume da pasta está acessível; se offline, oferece
    /// "Repetir" (após conectar a mídia) ou "Cancelar" — estilo ThumbsPlus.
    /// </summary>
    private async Task<bool> EnsureVolumeOnlineAsync(long folderId)
    {
        var folder = await _catalog.GetFolderAsync(folderId);
        if (folder?.Volume is null) return true;
        var vol = folder.Volume;
        if (vol.Kind == VolumeKind.Local)
        {
            while (!Directory.Exists(vol.RootPath))
            {
                var r = System.Windows.MessageBox.Show(
                    $"O volume \"{vol.Label}\" está offline\n({vol.RootPath}).\n\n" +
                    "Conecte a mídia/disco e tente novamente?",
                    "Volume offline", System.Windows.MessageBoxButton.YesNo,
                    System.Windows.MessageBoxImage.Warning);
                if (r != System.Windows.MessageBoxResult.Yes) return false;
            }
            return true;
        }
        // Volume remoto: tenta conectar; se falhar, oferece tentar de novo.
        while (true)
        {
            var s = await _catalog.StorageForAsync(vol);
            if (s is not null && await s.IsAvailableAsync()) return true;
            var r = System.Windows.MessageBox.Show(
                $"O volume remoto \"{vol.Label}\" não está acessível\n({vol.SerialOrEndpoint}).\n\n" +
                "Verifique a conexão e tente novamente?",
                "Volume remoto offline", System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning);
            if (r != System.Windows.MessageBoxResult.Yes) return false;
        }
    }

    private void CloseTab(TabViewModel? tab)
    {
        if (tab is null) return;
        var wasActive = tab == ActiveTab;
        Tabs.Remove(tab);
        if (wasActive) ActiveTab = Tabs.LastOrDefault();
    }

    private void ScanFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Digitalizar pasta para o catálogo"
        };
        if (dlg.ShowDialog() != true) return;

        var scan = new ScanService(_catalog.Options!);
        var storage = _catalog.LocalStorage;
        var scanTask = scan.EnqueueScan(_queue, storage, dlg.FolderName);
        // thumbnails só começam quando o scan termina
        _queue.Enqueue("Gerar thumbnails", TaskKind.Thumbnails, 0, async (t, ct) =>
        {
            while (scanTask.Status is TaskStatus.Queued or TaskStatus.Running)
                await Task.Delay(500, ct);
            if (scanTask.Status == TaskStatus.Completed)
            {
                await scan.GenerateMissingAsync(storage, t, ct, _catalog.StorageForAsync);
                await Application.Current.Dispatcher.InvokeAsync(async () =>
                {
                    await LoadNavAsync();
                    await RefreshActiveTab();
                });
            }
        });
    }

    /// <summary>Importa um catálogo ThumbsPlus (.tpdb8) para o catálogo aberto.</summary>
    private void ImportThumbsPlus()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Importar catálogo ThumbsPlus",
            Filter = "Catálogo ThumbsPlus (*.tpdb8;*.tpdb;*.mdb)|*.tpdb8;*.tpdb;*.mdb|Todos os arquivos|*.*"
        };
        if (dlg.ShowDialog() != true) return;

        var importTask = new ThumbsPlusImportService()
            .EnqueueImport(_queue, _catalog.Options!, dlg.FileName);
        _queue.Enqueue("Concluir importação", TaskKind.Other, 0, async (t, ct) =>
        {
            while (importTask.Status is TaskStatus.Queued or TaskStatus.Running)
                await Task.Delay(1000, ct);
            await Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                await LoadNavAsync();
                StatusLeft = importTask.Status == TaskStatus.Completed
                    ? "Catálogo ThumbsPlus importado"
                    : $"Importação terminou: {importTask.Status}";
            });
        });
        StatusLeft = "Importação ThumbsPlus enfileirada — acompanhe em Tarefas";
    }

    // ---- IA (opt-in — nenhum provider ativo por padrão) ----

    /// <summary>Resolve o provider de IA configurado; null + erro se inativo.</summary>
    private IAiProvider? ResolveAiProvider(out string? error)
    {
        error = null;
        switch (AppSettings.Get("aiProvider"))
        {
            case "onnx":
            {
                var dir = AppSettings.Get("aiModelDir") ?? "";
                var p = new OnnxAiProvider(dir);
                if (p.IsAvailableAsync().Result) return p;
                error = $"Modelo ONNX não encontrado em '{dir}'. "
                      + "Configure a pasta do modelo em Opções.";
                p.Dispose();
                return null;
            }
            case "api":
            {
                var ep = AppSettings.Get("aiEndpoint") ?? "";
                if (ep.Length == 0)
                { error = "Endpoint da API não configurado (Opções)."; return null; }
                var key = ProtectedSecrets.Unseal(AppSettings.Get("aiApiKey"));
                return new ExternalApiAiProvider(ep, key, AppSettings.Get("aiModel"));
            }
            default:
                error = "IA desativada — ative um provider em Ferramentas → Opções.";
                return null;
        }
    }

    /// <summary>Bytes para IA: prefere o thumbnail do catálogo (pequeno, já local).</summary>
    private async Task<byte[]?> ReadForAiAsync(FileItem item)
    {
        if (item.Thumbnail?.Data is { Length: > 0 } d) return d;
        await using var s = await OpenFileStreamAsync(item);
        if (s is null) return null;
        var ms = new MemoryStream();
        await s.CopyToAsync(ms);
        return ms.ToArray();
    }

    private List<long> SelectedOrTabIds() =>
        (SelectedFiles.Count > 0 ? SelectedFiles : ActiveTab?.Files.ToList() ?? [])
            .Select(c => c.Item.Id).ToList();

    private void EnqueueAiBatch(IAiProvider provider, string name,
        List<long> ids, Func<AiBatchService, long, CancellationToken, Task> op)
    {
        var batch = new AiBatchService(_catalog.Options!, provider, ReadForAiAsync);
        _queue.Enqueue($"{name} ({ids.Count} arquivos)", TaskKind.Batch, ids.Count,
            async (t, ct) =>
            {
                foreach (var id in ids)
                {
                    ct.ThrowIfCancellationRequested();
                    try { await op(batch, id, ct); } catch { /* arquivo indisponível */ }
                    t.DoneItems++;
                    t.Detail = $"{t.DoneItems}/{ids.Count}";
                }
                await Application.Current.Dispatcher.InvokeAsync(RefreshActiveTab);
            });
    }

    private void EnqueueAiTags()
    {
        var provider = ResolveAiProvider(out var err);
        if (provider is null) { StatusLeft = err; return; }
        var ids = SelectedOrTabIds();
        if (ids.Count == 0) return;
        EnqueueAiBatch(provider, "Auto-tag IA", ids,
            (b, id, ct) => b.AutoTagAsync(_catalog, id, ct));
        StatusLeft = "Auto-tag IA enfileirado";
    }

    private void EnqueueAiEmbeddings()
    {
        var provider = ResolveAiProvider(out var err);
        if (provider is null) { StatusLeft = err; return; }
        var ids = SelectedOrTabIds();
        if (ids.Count == 0) return;
        EnqueueAiBatch(provider, "Embeddings IA", ids,
            async (b, id, ct) => await b.EmbedFileAsync(id, ct));
        StatusLeft = "Geração de embeddings enfileirada";
    }

    private void EnqueueAiNsfw()
    {
        var provider = ResolveAiProvider(out var err);
        if (provider is null) { StatusLeft = err; return; }
        var ids = SelectedOrTabIds();
        if (ids.Count == 0) return;
        EnqueueAiBatch(provider, "Score NSFW (IA)", ids,
            async (b, id, ct) => await b.NsfwScanAsync(id, ct));
        StatusLeft = "Varredura NSFW enfileirada";
    }

    private void EnqueueAiFaces()
    {
        var provider = ResolveAiProvider(out var err);
        if (provider is null) { StatusLeft = err; return; }
        var ids = SelectedOrTabIds();
        if (ids.Count == 0) return;
        EnqueueAiBatch(provider, "Detecção de rostos (IA)", ids,
            async (b, id, ct) => await b.DetectFacesAsync(id, ct));
        StatusLeft = "Detecção de rostos enfileirada";
    }

    /// <summary>Busca semântica: descreve a imagem → embedding → top por cosseno.</summary>
    private async Task SemanticSearchUiAsync()
    {
        var provider = ResolveAiProvider(out var err);
        if (provider is null) { StatusLeft = err; return; }
        var text = MediaWorks.App.Views.InputDialog.Show(
            "Busca semântica (IA)",
            "Descreva o conteúdo procurado (ex.: \"gato preto na janela\"):", "");
        if (string.IsNullOrWhiteSpace(text)) return;
        var emb = await provider.EmbedTextAsync(text);
        if (emb is null)
        { StatusLeft = "Provider não oferece embedding de texto"; return; }
        var hits = await _catalog.SemanticSearchAsync(emb);
        var tab = new TabViewModel { Title = $"◈ {text}" };
        Tabs.Add(tab);
        foreach (var (f, _) in hits) tab.AddFile(f);
        ActiveTab = tab;
        StatusLeft = hits.Count > 0
            ? $"{hits.Count} resultado(s) por similaridade semântica"
            : "Nenhum embedding encontrado — rode 'Gerar embeddings (IA)' antes";
    }

    /// <summary>Apaga os thumbs dos arquivos da aba (ou seleção) e regera na fila.</summary>
    private void EnqueueRegenerateThumbs()
    {
        if (ActiveTab is null) return;
        var ids = (SelectedFiles.Count > 0 ? SelectedFiles : ActiveTab.Files.ToList())
            .Select(c => c.Item.Id).ToList();
        var storage = _catalog.LocalStorage;
        var scan = new ScanService(_catalog.Options!);
        _queue.Enqueue($"Regenerar {ids.Count} thumbnail(s)", TaskKind.Thumbnails,
            ids.Count, async (t, ct) =>
            {
                await _catalog.DeleteThumbnailsAsync(ids, ct);
                await scan.GenerateMissingAsync(storage, t, ct, _catalog.StorageForAsync);
                await Application.Current.Dispatcher.InvokeAsync(
                    async () => await RefreshActiveTab());
            });
    }

    /// <summary>Captura a tela inteira e salva PNG na pasta da aba ativa.</summary>
    private async Task CaptureScreenAsync()
    {
        if (ActiveTab?.FolderId is not long folderId) return;
        var folder = await _catalog.GetFolderAsync(folderId);
        if (folder is null) return;
        try
        {
            var x = (int)SystemParameters.VirtualScreenLeft;
            var y = (int)SystemParameters.VirtualScreenTop;
            var w = (int)SystemParameters.VirtualScreenWidth;
            var h = (int)SystemParameters.VirtualScreenHeight;
            using var bmp = new System.Drawing.Bitmap(w, h);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
                g.CopyFromScreen(x, y, 0, 0, bmp.Size,
                    System.Drawing.CopyPixelOperation.SourceCopy);
            var dir = Path.Combine(
                folder.Volume.RootPath,
                folder.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            var name = $"capture_{DateTime.Now:yyyyMMdd_HHmmss}.png";
            bmp.Save(Path.Combine(dir, name), System.Drawing.Imaging.ImageFormat.Png);
            StatusLeft = $"Captura salva: {name}";
            await EnqueueRescan(folder.Volume.RootPath);
        }
        catch (Exception ex) { StatusLeft = $"Falha ao capturar: {ex.Message}"; }
    }

    /// <summary>Adquire imagem de scanner/câmera (WIA) na pasta da aba.</summary>
    private async Task AcquireScannerAsync()
    {
        if (ActiveTab?.FolderId is not long folderId) return;
        var folder = await _catalog.GetFolderAsync(folderId);
        if (folder is null) return;
        var dir = Path.Combine(
            folder.Volume.RootPath,
            folder.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        try
        {
            var path = await Services.Acquisition.ScannerService.AcquireAsync(dir);
            if (path is null) { StatusLeft = "Aquisição cancelada"; return; }
            StatusLeft = $"Adquirido: {Path.GetFileName(path)}";
            await EnqueueRescan(folder.Volume.RootPath);
        }
        catch (Exception ex) { StatusLeft = $"Falha na aquisição: {ex.Message}"; }
    }

    /// <summary>Abre um .zip como aba navegável (thumbs on-the-fly).</summary>
    public async Task OpenZipTabAsync(FileCard card)
    {
        var path = FileOpsService.AbsolutePath(card.Item);
        var tab = new TabViewModel { Title = $"📦 {card.Name}" };
        Tabs.Add(tab);
        ActiveTab = tab;
        StatusLeft = "Lendo zip…";
        var items = await Task.Run(() => ZipBrowseService.ReadEntries(path));
        foreach (var f in items) tab.AddFile(f);
        StatusLeft = $"{items.Count} imagem(ns) em {card.Name}";
    }

    /// <summary>Cola imagem da área de transferência como PNG na pasta da aba.</summary>
    private async Task PasteClipboardImageAsync()
    {
        if (!Clipboard.ContainsImage() || ActiveTab?.FolderId is not long folderId)
        {
            StatusLeft = "Nenhuma imagem na área de transferência";
            return;
        }
        var folder = await _catalog.GetFolderAsync(folderId);
        if (folder is null) return;
        var dir = Path.Combine(
            folder.Volume.RootPath,
            folder.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        var name = $"clipboard_{DateTime.Now:yyyyMMdd_HHmmss}.png";
        try
        {
            var img = Clipboard.GetImage();
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
            await using var fs = File.Create(Path.Combine(dir, name));
            enc.Save(fs);
            fs.Close();
            StatusLeft = $"Imagem colada: {name}";
            await EnqueueRescan(folder.Volume.RootPath);
        }
        catch (Exception ex) { StatusLeft = $"Falha ao colar: {ex.Message}"; }
    }

    /// <summary>Abre aba com arquivos visualmente similares ao selecionado.</summary>
    private async Task FindSimilar()
    {
        if (SelectedFile is null) return;
        var tab = new TabViewModel { Title = $"≈ Similares: {SelectedFile.Name}" };
        Tabs.Add(tab);
        var files = await _catalog.FindSimilarAsync(SelectedFile.Item.Id);
        foreach (var f in files) tab.AddFile(f);
        ActiveTab = tab;
        StatusLeft = files.Count == 0
            ? "Nenhum similar encontrado (sem pHash?)"
            : $"{files.Count} similar(es)";
    }

    /// <summary>Abre aba com arquivos de cor dominante próxima à do selecionado.</summary>
    private async Task FindSimilarByColor()
    {
        if (SelectedFile is null) return;
        var tab = new TabViewModel { Title = $"≈ Cor: {SelectedFile.Name}" };
        Tabs.Add(tab);
        var files = await _catalog.FindSimilarByColorAsync(SelectedFile.Item.Id);
        foreach (var f in files) tab.AddFile(f);
        ActiveTab = tab;
        StatusLeft = files.Count == 0
            ? "Nenhuma cor similar encontrada (sem thumbnails?)"
            : $"{files.Count} de cor similar";
    }

    /// <summary>Importa arquivos soltos do Explorer na pasta da aba ativa.</summary>
    public async Task ImportDroppedAsync(string[] paths)
    {
        if (ActiveTab?.FolderId is not long folderId)
        {
            StatusLeft = "Solte os arquivos sobre uma aba de pasta para importar";
            return;
        }
        var folder = await _catalog.GetFolderAsync(folderId);
        if (folder is null) return;
        var destDir = Path.Combine(
            folder.Volume.RootPath,
            folder.RelativePath.Replace('/', Path.DirectorySeparatorChar));

        var files = paths.Where(File.Exists).ToList();
        var dirs = paths.Where(Directory.Exists).ToList();
        var copied = 0;
        foreach (var src in files)
        {
            var dest = Path.Combine(destDir, Path.GetFileName(src));
            if (File.Exists(dest)) continue;
            try { File.Copy(src, dest); copied++; }
            catch (Exception ex) { StatusLeft = $"Falha ao copiar: {ex.Message}"; }
        }
        foreach (var dir in dirs) // copia recursiva simples
            copied += CopyDir(dir, Path.Combine(destDir, Path.GetFileName(dir)));

        if (copied == 0)
        {
            StatusLeft = "Nenhum arquivo novo para importar";
            return;
        }
        StatusLeft = $"{copied} arquivo(s) copiados — re-digitalizando…";
        var scan = new ScanService(_catalog.Options!);
        var storage = _catalog.LocalStorage;
        var scanTask = scan.EnqueueScan(_queue, storage, folder.Volume.RootPath);
        _queue.Enqueue("Gerar thumbnails", TaskKind.Thumbnails, 0, async (t, ct) =>
        {
            while (scanTask.Status is TaskStatus.Queued or TaskStatus.Running)
                await Task.Delay(500, ct);
            if (scanTask.Status == TaskStatus.Completed)
                await scan.GenerateMissingAsync(storage, t, ct, _catalog.StorageForAsync);
        });
    }

    private static int CopyDir(string src, string dest)
    {
        var n = 0;
        Directory.CreateDirectory(dest);
        foreach (var f in Directory.EnumerateFiles(src))
        {
            var d = Path.Combine(dest, Path.GetFileName(f));
            if (File.Exists(d)) continue;
            File.Copy(f, d); n++;
        }
        foreach (var sub in Directory.EnumerateDirectories(src))
            n += CopyDir(sub, Path.Combine(dest, Path.GetFileName(sub)));
        return n;
    }

    /// <summary>Imprime a aba ativa como folha de contato (seleção ou todos).</summary>
    private void PrintActiveTab()
    {
        if (ActiveTab is null) return;
        var dlg = new System.Windows.Controls.PrintDialog();
        if (dlg.ShowDialog() != true) return;
        var cards = SelectedFiles.Count > 0 ? SelectedFiles : ActiveTab.Files.ToList();
        var items = cards
            .Select(c => (c.Item.Name, (byte[]?)c.Item.Thumbnail?.Data))
            .ToList();
        var paginator = new Views.ContactSheetPaginator(
            items, new Size(dlg.PrintableAreaWidth, dlg.PrintableAreaHeight));
        dlg.PrintDocument(paginator, $"MediaWorks — {ActiveTab.Title}");
        StatusLeft = $"Impressão enviada ({items.Count} itens)";
    }

    /// <summary>Recarrega os arquivos da aba ativa (pasta/galeria/etc.).</summary>
    public async Task RefreshActiveTab()
    {
        if (ActiveTab is null) return;
        var tab = ActiveTab;
        List<FileItem> files;
        if (tab.FolderId is long fid)
            files = await _catalog.GetFilesAsync(fid);
        else if (tab.GalleryId is long gid)
            files = await _catalog.GetGalleryFilesAsync(gid);
        else
            return; // busca/timeline/etc.: re-executar exigiria guardar a query
        tab.SetFiles(files);
        Raise(nameof(ActiveTab));
    }

    /// <summary>Move os arquivos selecionados para a pasta catalogada dada (drag→árvore).</summary>
    public async Task MoveSelectedToFolderAsync(long targetFolderId)
    {
        if (_catalog.Options is null || SelectedFiles.Count == 0) return;
        if (SelectedFiles.All(c => c.Item.FolderId == targetFolderId)) return;
        var folder = await _catalog.GetFolderAsync(targetFolderId);
        if (folder?.Volume is null || folder.Volume.Kind != VolumeKind.Local)
        {
            StatusLeft = "Destino não é um volume local";
            return;
        }
        var destDir = Path.Combine(
            folder.Volume.RootPath,
            folder.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        var ids = SelectedFiles.Select(c => c.Item.Id).ToList();
        var ops = new FileOpsService(_catalog.Options);
        var moved = await ops.TransferAsync(_catalog.LocalStorage, ids, destDir, true);
        await RefreshActiveTab();
        StatusLeft = $"{moved} arquivo(s) movidos para '{folder.Name}'";
    }

    /// <summary>Fecha o catálogo atual e limpa a UI.</summary>
    /// <summary>Registra a sessão e inicia o heartbeat (60s) de multi-instância.</summary>
    private async Task StartSessionAsync()
    {
        try
        {
            _sessionId = await _catalog.RegisterSessionAsync(
                System.Reflection.Assembly.GetExecutingAssembly()
                    .GetName().Version?.ToString());
            if (_sessionId is null) return;
            _heartbeat ??= new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Background)
            { Interval = TimeSpan.FromSeconds(60) };
            _heartbeat.Tick -= OnHeartbeatTick;
            _heartbeat.Tick += OnHeartbeatTick;
            _heartbeat.Start();
            await HeartbeatNowAsync();
        }
        catch { /* catálogo sem tabela de sessões (schema antigo) */ }
    }

    private async void OnHeartbeatTick(object? sender, EventArgs e)
        => await HeartbeatNowAsync();

    private async Task HeartbeatNowAsync()
    {
        if (_sessionId is null) return;
        try
        {
            var n = await _catalog.HeartbeatAsync(_sessionId);
            SessionsText = n <= 1 ? "1 instância" : $"{n} instâncias";
        }
        catch { }
    }

    /// <summary>Encerra a sessão no catálogo (fechar catálogo/app).</summary>
    public async Task EndSessionAsync()
    {
        _heartbeat?.Stop();
        if (_sessionId is not null)
        {
            try { await _catalog.EndSessionAsync(_sessionId); }
            catch { }
            _sessionId = null;
        }
        SessionsText = "";
    }

    private async Task CloseCatalog()
    {
        await EndSessionAsync();
        _watchers?.Sync([]);
        _catalog.Close();
        Tabs.Clear();
        ActiveTab = null;
        BuildEmptyNav();
        CatalogStatus = "Sem catálogo";
        StatusLeft = "Catálogo fechado";
        Raise(nameof(CatalogIsOpen));
        ScanFolderCommand.RaiseCanExecuteChanged();
        await Task.CompletedTask;
    }

    private void RefreshRecentCatalogs()
    {
        RecentCatalogs.Clear();
        foreach (var r in _catalog.RecentCatalogs) RecentCatalogs.Add(r);
    }

    private async Task RemoveFromGallery()
    {
        if (ActiveTab?.GalleryId is not long gid || SelectedFiles.Count == 0) return;
        var ids = SelectedFiles.Select(c => c.Item.Id).ToList();
        await _catalog.RemoveFromGalleryAsync(gid, ids);
        foreach (var c in SelectedFiles.ToList())
        {
            ActiveTab.Files.Remove(c);
            ActiveTab.AllFiles.Remove(c);
        }
        StatusLeft = $"{ids.Count} item(ns) removidos da galeria";
    }

    private async Task SaveAsGallery()
    {
        if (ActiveTab is null || ActiveTab.Files.Count == 0) return;
        var name = MediaWorks.App.Views.InputDialog.Show(
            "Salvar como galeria",
            "Nome da galeria com os itens desta aba:",
            ActiveTab.Title ?? "Nova galeria");
        if (string.IsNullOrWhiteSpace(name)) return;
        var g = await _catalog.CreateGalleryAsync(name);
        if (g is null) return;
        await _catalog.AddToGalleryAsync(g.Id, ActiveTab.Files.Select(c => c.Item.Id));
        await LoadNavAsync();
        StatusLeft = $"Galeria \"{g.Name}\" criada com {ActiveTab.Files.Count} itens";
    }

    /// <summary>Cria uma galeria inteligente por regra (dialog → catálogo → nav).</summary>
    private async Task NewSmartGalleryAsync()
    {
        var dlg = new Views.SmartGalleryDialog { Owner = Application.Current.MainWindow };
        if (dlg.ShowDialog() != true) return;
        var g = await _catalog.CreateSmartGalleryAsync(dlg.GalleryName, dlg.BuildRule());
        if (g is null) return;
        StatusLeft = $"Galeria inteligente '{g.Name}' criada";
        await LoadNavAsync();
    }

    /// <summary>Exporta o catálogo inteiro para JSON (backup/portabilidade).</summary>
    private async Task ExportCatalogAsync()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar catálogo",
            Filter = "JSON (*.json)|*.json",
            FileName = $"mediaworks_catalog_{DateTime.Now:yyyyMMdd}.json"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await new CatalogExportService(_catalog.Options).ExportJsonAsync(dlg.FileName);
            StatusLeft = $"Catálogo exportado: {dlg.FileName}";
        }
        catch (Exception ex) { StatusLeft = $"Falha ao exportar: {ex.Message}"; }
    }

    private void ExportWebGallery()
    {
        if (ActiveTab is null) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog
        { Title = "Pasta de destino da galeria web" };
        if (dlg.ShowDialog() != true) return;

        var cards = SelectedFiles.Count > 0 ? SelectedFiles.ToList() : ActiveTab.Files.ToList();
        var files = cards.Select(c => (
            c.Item,
            (byte[]?)c.Item.Thumbnail?.Data,
            (Func<CancellationToken, Task<Stream>>)(async ct =>
                await OpenFileStreamAsync(c.Item)
                    ?? throw new FileNotFoundException(c.Item.Name)))).ToList();
        var title = ActiveTab.Title ?? "Galeria MediaWorks";
        var outDir = dlg.FolderName;

        _queue.Enqueue($"Exportar galeria web ({files.Count} itens)", TaskKind.Export,
            files.Count, async (t, ct) =>
            {
                var index = await new WebGalleryService().ExportAsync(files, outDir, title, ct);
                t.DoneItems = files.Count;
                t.Detail = index;
            });
        StatusLeft = "Galeria web enfileirada para exportação";
    }

    /// <summary>Enfileira a migração do catálogo aberto para outro provider.</summary>
    public async Task MigrateCatalogAsync(CatalogProvider provider, string connectionString)
    {
        if (_catalog.Options is null) return;
        var target = new CatalogOptions(provider, connectionString);
        await CatalogContextFactory.EnsureCreatedAsync(target);
        var migTask = new CatalogMigrationService()
            .Enqueue(_queue, _catalog.Options, target);
        _queue.Enqueue("Concluir migração", TaskKind.Other, 0, async (t, ct) =>
        {
            while (migTask.Status is TaskStatus.Queued or TaskStatus.Running)
                await Task.Delay(1000, ct);
            await Application.Current.Dispatcher.InvokeAsync(() =>
                StatusLeft = migTask.Status == TaskStatus.Completed
                    ? "Migração concluída — abra o novo catálogo por 'Abrir catálogo'"
                    : $"Migração terminou: {migTask.Status}");
        });
    }

    public async Task CreateCatalogAsync(CatalogProvider provider, string connectionString)
    {
        var opts = new CatalogOptions(provider, connectionString);
        await _catalog.CreateAsync(opts);
        await LoadNavAsync();
        RefreshRecentCatalogs();
        await StartSessionAsync();
        CatalogStatus = $"{provider} · conectado";
        ScanFolderCommand.RaiseCanExecuteChanged();
        Raise(nameof(CatalogIsOpen));
    }

    /// <summary>Abre um catálogo existente (ex.: item de "recentes").</summary>
    public async Task<bool> OpenCatalogAsync(CatalogOptions opts)
    {
        if (!await _catalog.OpenAsync(opts))
        {
            CatalogStatus = "Sem catálogo";
            StatusLeft = "Não foi possível conectar ao catálogo";
            return false;
        }
        await LoadNavAsync();
        RefreshRecentCatalogs();
        await StartSessionAsync();
        CatalogStatus = $"{opts.Provider} · conectado";
        ScanFolderCommand.RaiseCanExecuteChanged();
        Raise(nameof(CatalogIsOpen));
        return true;
    }

    public void RefreshTasks()
    {
        RunningTasks.Clear();
        foreach (var t in _queue.Tasks.Where(t =>
            t.Status is TaskStatus.Running or TaskStatus.Queued or TaskStatus.Paused))
            RunningTasks.Add(t);
        Raise(nameof(TasksSummary));
        UpdateStatus();
    }

    /// <summary>Renomeia o arquivo selecionado (chamado pelo diálogo).</summary>
    public async Task RenameSelectedAsync(string newName)
    {
        if (SelectedFile is null || _catalog.Options is null) return;
        var ops = new FileOpsService(_catalog.Options);
        await ops.RenameAsync(_catalog.LocalStorage, SelectedFile.Item.Id, newName);
        SelectedFile.Item.Name = newName;
        if (ActiveTab is not null)
        {
            var idx = ActiveTab.Files.IndexOf(SelectedFile);
            ActiveTab.Files[idx] = new FileCard { Item = SelectedFile.Item };
        }
    }

    /// <summary>Exclui os arquivos selecionados (disco + catálogo).</summary>
    public async Task DeleteSelectedAsync()
    {
        if (_catalog.Options is null || SelectedFiles.Count == 0) return;
        var confirm = MessageBox.Show(
            $"Excluir {SelectedFiles.Count} arquivo(s) do disco e do catálogo?",
            "Excluir arquivos", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;
        var ops = new FileOpsService(_catalog.Options);
        var ids = SelectedFiles.Select(c => c.Item.Id).ToList();
        var removed = await ops.DeleteAsync(_catalog.LocalStorage, ids);
        if (ActiveTab is not null)
            foreach (var c in SelectedFiles.ToList())
            {
                ActiveTab.Files.Remove(c);
                ActiveTab.AllFiles.Remove(c);
            }
        UpdateStatus();
    }

    /// <summary>Copia ou move os arquivos selecionados para uma pasta de destino.</summary>
    public async Task TransferSelectedAsync(bool move)
    {
        if (_catalog.Options is null || SelectedFiles.Count == 0) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = move ? "Mover para pasta…" : "Copiar para pasta…"
        };
        if (dlg.ShowDialog() != true) return;

        var ops = new FileOpsService(_catalog.Options);
        var ids = SelectedFiles.Select(c => c.Item.Id).ToList();
        await ops.TransferAsync(_catalog.LocalStorage, ids, dlg.FolderName, move);
        if (move && ActiveTab is not null)
            foreach (var c in SelectedFiles.ToList())
            {
                ActiveTab.Files.Remove(c);
                ActiveTab.AllFiles.Remove(c);
            }
        UpdateStatus();
    }

    /// <summary>Texto da busca global (toolbar).</summary>
    public string? SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value)) SearchCommand.RaiseCanExecuteChanged();
        }
    }
    private string? _searchText;

    /// <summary>Busca global por nome/keyword/anotação — abre aba de resultados.</summary>
    public async Task SearchAsync()
    {
        var term = SearchText?.Trim();
        if (string.IsNullOrEmpty(term)) return;
        var results = await _catalog.SearchFilesAsync(term);
        var tab = new TabViewModel { Title = $"Busca: {term}" };
        Tabs.Add(tab);
        foreach (var f in results) tab.AddFile(f);
        ActiveTab = tab;
    }

    /// <summary>Guarda la búsqueda actual con nombre y refresca el árbol.</summary>
    public async Task SaveSearchAsync(string name)
    {
        var term = SearchText?.Trim();
        if (string.IsNullOrEmpty(term)) return;
        await _catalog.SaveSearchAsync(name,
            System.Text.Json.JsonSerializer.Serialize(new { term }));
        await LoadNavAsync();
    }

    /// <summary>Ejecuta una búsqueda guardada por id.</summary>
    private async Task RunSavedSearchAsync(long id)
    {
        var saved = (await _catalog.GetSavedSearchesAsync()).FirstOrDefault(s => s.Id == id);
        if (saved is null) return;
        SearchCriteria? crit = null;
        try
        {
            var dict = System.Text.Json.JsonSerializer.Deserialize<
                Dictionary<string, System.Text.Json.JsonElement>>(saved.CriteriaJson);
            if (dict?.Count == 1 && dict.TryGetValue("term", out var t))
                crit = new SearchCriteria { Term = t.GetString() };
            else
                crit = System.Text.Json.JsonSerializer.Deserialize<SearchCriteria>(
                    saved.CriteriaJson,
                    new System.Text.Json.JsonSerializerOptions
                    { PropertyNameCaseInsensitive = true });
        }
        catch { }
        if (crit is null) return;
        var results = await _catalog.SearchFilesAsync(crit);
        var tab = new TabViewModel { Title = $"🔎 {saved.Name}" };
        Tabs.Add(tab);
        foreach (var f in results) tab.AddFile(f);
        ActiveTab = tab;
    }

    /// <summary>Conecta a um servidor FTP/SFTP e digitaliza a pasta remota.</summary>
    private async Task RemoteScanAsync()
    {
        if (_catalog.Options is null) return;
        var dlg = new Views.RemoteScanDialog { Owner = Application.Current.MainWindow };
        if (dlg.ShowDialog() != true) return;
        StatusLeft = $"Conectando a {dlg.Host}…";
        IStorageProvider? storage = dlg.Proto == "sftp"
            ? await Storage.Remote.SftpStorageProvider.ConnectAsync(
                dlg.Host, dlg.Port, dlg.User, dlg.Password)
            : await Storage.Remote.FtpStorageProvider.ConnectAsync(
                dlg.Host, dlg.Port, dlg.User, dlg.Password, dlg.UseSsl);
        if (storage is null)
        {
            StatusLeft = $"Falha ao conectar em {dlg.Host}:{dlg.Port}";
            return;
        }
        var kind = dlg.Proto == "sftp" ? VolumeKind.Sftp : VolumeKind.Ftp;
        var endpoint = $"{dlg.Proto}://{dlg.Host}:{dlg.Port}";
        var credRef = RemoteCredentials.Pack(new RemoteCredentials.Spec(
            dlg.Proto, dlg.Host, dlg.Port, dlg.User, dlg.Password, dlg.UseSsl));
        var scan = new ScanService(_catalog.Options);
        var basePath = dlg.BasePath;
        var scanTask = scan.EnqueueScan(_queue, storage, basePath,
            dlg.Label ?? $"{dlg.Host}:{basePath}", kind, endpoint, credRef);
        _queue.Enqueue("Gerar thumbnails", TaskKind.Thumbnails, 0, async (t, ct) =>
        {
            while (scanTask.Status is TaskStatus.Queued or TaskStatus.Running)
                await Task.Delay(500, ct);
            if (scanTask.Status == TaskStatus.Completed)
            {
                await scan.GenerateMissingAsync(storage, t, ct, _catalog.StorageForAsync);
                await Application.Current.Dispatcher.InvokeAsync(async () =>
                {
                    await LoadNavAsync();
                    await RefreshActiveTab();
                });
            }
        });
        StatusLeft = $"Digitalização enfileirada: {endpoint}{basePath}";
    }

    /// <summary>
    /// Stream de leitura do arquivo: disco local ou provider remoto do volume
    /// (usado pelo visualizador/slideshow quando o arquivo não está no disco).
    /// </summary>
    public async Task<Stream?> OpenFileStreamAsync(FileItem item)
    {
        var vol = item.Folder?.Volume;
        if (vol is null || vol.Kind == VolumeKind.Local)
        {
            var p = FileOpsService.AbsolutePath(item);
            return File.Exists(p)
                ? new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                : null;
        }
        var s = await _catalog.StorageForAsync(vol);
        if (s is null) return null;
        try { return await s.OpenReadAsync(FileOpsService.AbsolutePath(item)); }
        catch { return null; }
    }

    /// <summary>Define o arquivo selecionado como papel de parede (baixa para temp se remoto).</summary>
    private async Task SetWallpaperAsync()
    {
        if (SelectedFile is null) return;
        var path = FileOpsService.AbsolutePath(SelectedFile.Item);
        if (!File.Exists(path))
        {
            var s = await OpenFileStreamAsync(SelectedFile.Item);
            if (s is null) { StatusLeft = "Arquivo indisponível"; return; }
            path = Path.Combine(Path.GetTempPath(),
                $"mw_wallpaper{SelectedFile.Item.Extension}");
            await using (s)
            await using (var w = File.Create(path))
                await s.CopyToAsync(w);
        }
        StatusLeft = Infrastructure.WallpaperService.Set(path)
            ? $"Papel de parede definido: {SelectedFile.Name}"
            : "Não foi possível definir o papel de parede";
    }

    /// <summary>Enfileira verificação de arquivos ausentes ("limpeza do catálogo").</summary>
    private void EnqueueCleanupMissing()
    {
        if (_catalog.Options is null) return;
        var scan = new ScanService(_catalog.Options);
        var storage = _catalog.LocalStorage;
        _queue.Enqueue("Verificar arquivos ausentes", TaskKind.Scan, 0, async (t, ct) =>
        {
            var n = await scan.RemoveMissingAsync(storage, t, ct, _catalog.StorageForAsync);
            await Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                await LoadNavAsync();
                await RefreshActiveTab();
                StatusLeft = $"{n} entrada(s) ausente(s) removidas do catálogo";
            });
        });
    }

    /// <summary>Re-digitaliza o volume do nó (menu de contexto da árvore).</summary>
    private async Task RescanNodeAsync(NavNode? node)
    {
        if (node is null || !_catalog.IsOpen) return;
        var volumeId = node.VolumeId
            ?? (node.FolderId is long fid
                ? (await _catalog.GetFolderAsync(fid))?.VolumeId
                : null);
        if (volumeId is null) return;
        var vols = await _catalog.GetVolumesAsync();
        var vol = vols.FirstOrDefault(v => v.Id == volumeId);
        if (vol is null) return;
        await EnqueueRescan(vol.RootPath);
    }

    /// <summary>Remove pasta/volume/galeria do catálogo (com confirmação).</summary>
    private async Task RemoveNodeAsync(NavNode? node)
    {
        if (node is null || !_catalog.IsOpen) return;
        var (what, action) = node switch
        {
            { VolumeId: not null } => ($"o volume \u0022{node.Name}\u0022 e todo o seu conteúdo",
                (Func<Task>)(async () =>
                    await _catalog.DeleteVolumeAsync(node.VolumeId!.Value))),
            { FolderId: not null } => ($"a pasta \u0022{node.Name}\u0022 e suas subpastas",
                (Func<Task>)(async () =>
                    await _catalog.DeleteFolderAsync(node.FolderId!.Value))),
            { GalleryId: not null } => ($"a galeria \u0022{node.Name}\u0022",
                (Func<Task>)(async () =>
                    await _catalog.DeleteGalleryAsync(node.GalleryId!.Value))),
            _ => ("", (Func<Task>)(() => Task.CompletedTask))
        };
        if (what.Length == 0) return;
        var r = System.Windows.MessageBox.Show(
            "Remover " + what + " do catálogo?\n\n" +
            "Os arquivos no disco/servidor NÃO serão apagados.",
            "Remover do catálogo", System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Warning);
        if (r != System.Windows.MessageBoxResult.Yes) return;
        await action();
        await LoadNavAsync();
        await RefreshActiveTab();
        StatusLeft = "Removido do catálogo";
    }

    /// <summary>Abre o mapa interativo (WebView2+Leaflet) com todos os arquivos com GPS.</summary>
    private async Task OpenMapAsync()
    {
        if (_catalog.Options is null) return;
        StatusLeft = "Carregando arquivos com GPS…";
        var files = await _catalog.GetGpsFilesAsync();
        var markers = new List<Views.MapWindow.Marker>();
        foreach (var f in files)
        {
            var meta = f.MetadataJson is null ? null
                : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(f.MetadataJson);
            if (meta is null) continue;
            var g = GpsParser.FromMetadata(meta);
            if (g is { } gps) markers.Add(new Views.MapWindow.Marker(gps.Lat, gps.Lon, f.Name));
        }
        if (markers.Count == 0)
        {
            StatusLeft = "Nenhum arquivo com coordenadas GPS no catálogo";
            return;
        }
        StatusLeft = $"Mapa: {markers.Count} arquivos com GPS";
        new Views.MapWindow(markers) { Owner = Application.Current.MainWindow }.Show();
    }

    /// <summary>Recorta o arquivo exibido no viewer (coords em pixels da imagem).</summary>
    public async Task<bool> CropFileAsync(FileItem item, int x, int y, int w, int h)
    {
        if (_catalog.Options is null) return false;
        await using var ctx = CatalogContextFactory.Create(_catalog.Options);
        var vol = item.Folder?.Volume;
        var storage = vol is null ? _catalog.LocalStorage
            : await _catalog.StorageForAsync(vol) ?? _catalog.LocalStorage;
        if (!storage.CanWrite) return false;
        var ok = await new Services.Editing.ImageEditService()
            .CropAsync(ctx, storage, item, x, y, w, h);
        if (ok)
        {
            await RefreshActiveTab();
            StatusLeft = $"Recorte aplicado: {item.Name}";
        }
        return ok;
    }

    /// <summary>Enfileira regeneração de thumbnails da seleção.</summary>
    private void RegenThumbs()
    {
        if (_catalog.Options is null || SelectedFiles.Count == 0) return;
        var ids = SelectedFiles.Select(c => c.Item.Id).ToList();
        var scan = new ScanService(_catalog.Options);
        var storage = _catalog.LocalStorage;
        _queue.Enqueue($"Regerar thumbnails ({ids.Count})",
            TaskKind.Thumbnails, ids.Count,
            async (t, ct) => await scan.GenerateForAsync(ids, storage, t, ct, _catalog.StorageForAsync));
        StatusLeft = $"Regeração enfileirada ({ids.Count} arquivos)";
    }

    /// <summary>Abre o diálogo de busca avançada e executa (ou salva) a busca.</summary>
    private async Task AdvancedSearchAsync()
    {
        var fields = await _catalog.GetUserFieldsAsync();
        var dlg = new Views.SearchDialog(fields.Select(f => f.Name))
        { Owner = Application.Current.MainWindow };
        if (dlg.ShowDialog() != true) return;
        var criteria = dlg.BuildCriteria();
        if (dlg.SavedName is { } savedName)
        {
            await _catalog.SaveSearchAsync(savedName,
                System.Text.Json.JsonSerializer.Serialize(criteria));
            await LoadNavAsync();
        }
        var results = await _catalog.SearchFilesAsync(criteria);
        var tab = new TabViewModel { Title = $"🔎 {dlg.SavedName ?? "Busca avançada"}" };
        Tabs.Add(tab);
        foreach (var f in results) tab.AddFile(f);
        ActiveTab = tab;
        StatusLeft = $"{results.Count} resultado(s)";
    }

    // ---------- Campos de usuario (passthrough al diálogo) ----------

    public Task<List<MediaWorks.Core.Entities.UserField>> GetUserFieldsAsync()
        => _catalog.GetUserFieldsAsync();

    public async Task CreateUserFieldAsync(string name)
        => await _catalog.CreateUserFieldAsync(name);

    public async Task SetFieldValueAsync(long fieldId, string? value)
    {
        if (SelectedFiles.Count == 0) return;
        foreach (var c in SelectedFiles)
            await _catalog.SetFieldValueAsync(c.Item.Id, fieldId, value);
        await LoadSelectedFieldValuesAsync();
    }

    /// <summary>Se o usuário ativou, escreve sidecars .xmp dos arquivos afetados.</summary>
    private void MaybeWriteSidecars(IEnumerable<long> ids)
    {
        if (!Infrastructure.AppSettings.Get("writeXmpSidecars", false)) return;
        var list = ids.ToList();
        if (list.Count == 0) return;
        var storage = _catalog.LocalStorage;
        _queue.Enqueue($"Sidecars XMP ({list.Count})", TaskKind.Other, list.Count,
            async (t, ct) =>
            {
                var files = await _catalog.GetFileEntitiesAsync(list, ct);
                foreach (var f in files)
                {
                    await XmpSidecarService.WriteAsync(storage, f, f.Annotation?.Text, ct);
                    t.DoneItems++;
                    t.Detail = f.Name;
                }
            });
    }

    /// <summary>Define rating (0–5) nos arquivos selecionados.</summary>
    public async Task SetRatingAsync(object? param)
    {
        if (!byte.TryParse(param?.ToString(), out var rating) || SelectedFiles.Count == 0)
            return;
        var ids = SelectedFiles.Select(c => c.Item.Id).ToList();
        await _catalog.SetRatingAsync(ids, rating);
        RefreshCards(c => c.Item.Rating = rating);
        MaybeWriteSidecars(ids);
    }

    /// <summary>Atribui keywords (separadas por vírgula) à seleção.</summary>
    public async Task AddKeywordsAsync(string csv)
    {
        var names = csv.Split(',', ';').Select(s => s.Trim()).Where(s => s.Length > 0);
        var ids = SelectedFiles.Select(c => c.Item.Id).ToList();
        await _catalog.AddKeywordsAsync(ids, names);
        MaybeWriteSidecars(ids);
    }

    /// <summary>Salva anotação do arquivo selecionado.</summary>
    public async Task SetAnnotationAsync(string text)
    {
        if (SelectedFile is null) return;
        await _catalog.SetAnnotationAsync(SelectedFile.Item.Id, text);
        MaybeWriteSidecars([SelectedFile.Item.Id]);
    }

    public async Task<string> GetAnnotationAsync()
        => SelectedFile is null ? "" : (await _catalog.GetAnnotationAsync(SelectedFile.Item.Id)) ?? "";

    /// <summary>Aplica color label (null/"none" limpa) à seleção.</summary>
    public async Task SetColorLabelAsync(object? param)
    {
        var label = param?.ToString();
        if (label is "none" or "") label = null;
        if (SelectedFiles.Count == 0) return;
        var ids = SelectedFiles.Select(c => c.Item.Id).ToList();
        await _catalog.SetColorLabelAsync(ids, label);
        RefreshCards(c => c.Item.ColorLabel = label);
        MaybeWriteSidecars(ids);
    }

    /// <summary>Aplica flag pick(+1)/reject(−1)/none(0) à seleção.</summary>
    public async Task SetFlagAsync(object? param)
    {
        if (!sbyte.TryParse(param?.ToString(), out var flag) || SelectedFiles.Count == 0)
            return;
        await _catalog.SetFlagAsync(SelectedFiles.Select(c => c.Item.Id), flag);
        RefreshCards(c => c.Item.Flag = flag);
    }

    /// <summary>Rotaciona a seleção (graus CW) em tarefa de fundo.</summary>
    public void EnqueueRotate(object? param)
    {
        if (!int.TryParse(param?.ToString(), out var deg) || SelectedFiles.Count == 0) return;
        var cards = SelectedFiles.ToList();
        _queue.Enqueue($"Rotacionar {deg}° — {cards.Count} arquivo(s)", TaskKind.Batch,
            cards.Count, async (t, ct) =>
            {
                await using var ctx = CatalogContextFactory.Create(_catalog.Options!);
                var svc = new MediaWorks.Services.Editing.ImageEditService();
                foreach (var c in cards)
                {
                    t.Detail = c.Name;
                    await svc.RotateAsync(ctx, _catalog.LocalStorage, c.Item, deg, ct);
                    t.DoneItems++;
                }
                RefreshCardsOnUi(c => c.Item.Width = c.Item.Width); // força rebind do thumb
            });
    }

    /// <summary>Converte a seleção para outro formato em tarefa de fundo.</summary>
    public void EnqueueConvert(string targetExt, int quality)
    {
        var cards = SelectedFiles.ToList();
        _queue.Enqueue($"Converter para {targetExt} — {cards.Count} arquivo(s)", TaskKind.Batch,
            cards.Count, async (t, ct) =>
            {
                await using var ctx = CatalogContextFactory.Create(_catalog.Options!);
                var svc = new MediaWorks.Services.Editing.ImageEditService();
                foreach (var c in cards)
                {
                    t.Detail = c.Name;
                    await svc.ConvertAsync(ctx, _catalog.LocalStorage, c.Item,
                        targetExt, quality, ct);
                    t.DoneItems++;
                }
            });
    }

    /// <summary>Aplica filtro (grayscale/sepia/invert) na seleção em tarefa de fundo.</summary>
    public void EnqueueFilter(string? filter)
    {
        if (filter is null || _catalog.Options is null) return;
        var cards = SelectedFiles.ToList();
        _queue.Enqueue($"Filtro {filter} — {cards.Count} arquivo(s)", TaskKind.Batch,
            cards.Count, async (t, ct) =>
            {
                await using var ctx = CatalogContextFactory.Create(_catalog.Options);
                var svc = new Services.Editing.ImageEditService();
                foreach (var c in cards)
                {
                    t.Detail = c.Name;
                    var st = c.Item.Folder?.Volume is { } v
                        ? await _catalog.StorageForAsync(v) ?? _catalog.LocalStorage
                        : _catalog.LocalStorage;
                    if (st.CanWrite)
                        await svc.ApplyFilterAsync(ctx, st, c.Item, filter, ct);
                    t.DoneItems++;
                }
                await Application.Current.Dispatcher.InvokeAsync(
                    async () => await RefreshActiveTab());
            });
    }

    /// <summary>Roda um batch set (passos composáveis) sobre a seleção em tarefa de fundo.</summary>
    public void EnqueueBatch(List<Services.Editing.BatchStep> steps)
    {
        if (_catalog.Options is null || steps.Count == 0) return;
        var cards = SelectedFiles.ToList();
        _queue.Enqueue($"Batch ({steps.Count} passos) — {cards.Count} arquivo(s)",
            TaskKind.Batch, cards.Count, async (t, ct) =>
            {
                await using var ctx = CatalogContextFactory.Create(_catalog.Options);
                var engine = new Services.Editing.BatchEngine(_catalog);
                // agrupa por volume: storage por grupo + índice de rename sequencial
                var groups = cards.GroupBy(c => c.Item.Folder?.Volume?.Id ?? 0);
                foreach (var g in groups)
                {
                    var vol = g.First().Item.Folder?.Volume;
                    var st = vol is not null
                        ? await _catalog.StorageForAsync(vol) ?? _catalog.LocalStorage
                        : _catalog.LocalStorage;
                    if (!st.CanWrite) continue;
                    await engine.RunAsync(ctx, st,
                        g.Select(c => c.Item).ToList(), steps,
                        name => LoadBatchSet(name), t, ct);
                }
                await Application.Current.Dispatcher.InvokeAsync(RefreshActiveTab);
            });
    }

    /// <summary>Resolve set salvo em settings (passo "set" — set chamando set).</summary>
    private static List<Services.Editing.BatchStep>? LoadBatchSet(string name)
    {
        var json = Infrastructure.AppSettings.Get("batchSets");
        if (json is null) return null;
        try
        {
            return System.Text.Json.JsonSerializer
                .Deserialize<List<Services.Editing.BatchSet>>(json)
                ?.FirstOrDefault(x => x.Name == name)?.Steps;
        }
        catch { return null; }
    }

    /// <summary>Aplica marca d'água de texto na seleção em tarefa de fundo.</summary>
    public void EnqueueWatermark(string text, float opacity)
    {
        var cards = SelectedFiles.ToList();
        _queue.Enqueue($"Marca d'água — {cards.Count} arquivo(s)", TaskKind.Batch,
            cards.Count, async (t, ct) =>
            {
                await using var ctx = CatalogContextFactory.Create(_catalog.Options!);
                var svc = new MediaWorks.Services.Editing.ImageEditService();
                foreach (var c in cards)
                {
                    t.Detail = c.Name;
                    await svc.WatermarkAsync(ctx, _catalog.LocalStorage, c.Item,
                        text, opacity, ct);
                    t.DoneItems++;
                }
                RefreshCardsOnUi(c => c.Item.Width = c.Item.Width);
            });
    }

    /// <summary>Redimensiona a seleção (cópias "_WxH") em tarefa de fundo.</summary>
    public void EnqueueResize(int? width, int? height)
    {
        var cards = SelectedFiles.ToList();
        _queue.Enqueue($"Redimensionar — {cards.Count} arquivo(s)", TaskKind.Batch,
            cards.Count, async (t, ct) =>
            {
                await using var ctx = CatalogContextFactory.Create(_catalog.Options!);
                var svc = new MediaWorks.Services.Editing.ImageEditService();
                foreach (var c in cards)
                {
                    t.Detail = c.Name;
                    await svc.ResizeCopyAsync(ctx, _catalog.LocalStorage, c.Item,
                        width, height, ct);
                    t.DoneItems++;
                }
            });
    }

    /// <summary>Renomeia a seleção em lote com padrão estilo ThumbsPlus.</summary>
    public void EnqueueBatchRename(string pattern, int startAt)
    {
        var cards = SelectedFiles.ToList();
        _queue.Enqueue($"Renomear em lote — {cards.Count} arquivo(s)", TaskKind.Batch,
            cards.Count, async (t, ct) =>
            {
                var ops = new FileOpsService(_catalog.Options!);
                for (var i = 0; i < cards.Count; i++)
                {
                    var c = cards[i];
                    t.Detail = c.Name;
                    var newName = MediaWorks.Services.Editing.BatchRenameService
                        .Apply(pattern, c.Name, i, startAt);
                    if (newName != c.Name)
                    {
                        try { await ops.RenameAsync(_catalog.LocalStorage, c.Item.Id, newName, ct); }
                        catch { /* nome em uso/conflito — pula */ }
                        c.Item.Name = newName;
                    }
                    t.DoneItems++;
                }
                RefreshCardsOnUi(_ => { });
            });
    }

    private void RefreshCardsOnUi(Action<FileCard> mutate)
        => System.Windows.Application.Current?.Dispatcher.Invoke(() => RefreshCards(mutate));

    /// <summary>Abre aba com arquivos duplicados (perceptual hash similar).</summary>
    public async Task FindDuplicatesAsync()
    {
        var dups = await _catalog.FindDuplicatesAsync();
        var tab = new TabViewModel { Title = $"Duplicatas ({dups.Count})" };
        Tabs.Add(tab);
        foreach (var f in dups) tab.AddFile(f);
        ActiveTab = tab;
        if (dups.Count == 0)
            StatusLeft = "Nenhuma duplicata encontrada — gere thumbnails primeiro";
    }

    private void RefreshCards(Action<FileCard> mutate)
    {
        if (ActiveTab is null) return;
        foreach (var c in SelectedFiles)
        {
            mutate(c);
            var i = ActiveTab.Files.IndexOf(c);
            if (i >= 0) ActiveTab.Files[i] = new FileCard { Item = c.Item };
        }
    }

    /// <summary>Cria galeria e atualiza a árvore.</summary>
    public async Task CreateGalleryAsync(string name)
    {
        if (await _catalog.CreateGalleryAsync(name) is not null)
            await LoadNavAsync();
    }

    /// <summary>Adiciona a seleção a uma galeria existente.</summary>
    public async Task AddSelectionToGalleryAsync(long galleryId)
        => await _catalog.AddToGalleryAsync(galleryId,
            SelectedFiles.Select(c => c.Item.Id));

    public Task<List<MediaWorks.Core.Entities.Gallery>> GetGalleriesAsync()
        => _catalog.GetGalleriesAsync();

    /// <summary>Reordena os arquivos da aba ativa conforme SortMode.</summary>
    private void ApplySort()
    {
        if (ActiveTab is null) return;
        var sorted = _sortMode switch
        {
            "Data" => ActiveTab.Files.OrderByDescending(f => f.Item.ModifiedUtc).ToList(),
            "Tamanho" => ActiveTab.Files.OrderByDescending(f => f.Item.Size).ToList(),
            "Tipo" => ActiveTab.Files.OrderBy(f => f.Item.Kind).ThenBy(f => f.Name).ToList(),
            _ => ActiveTab.Files.OrderBy(f => f.Name).ToList()
        };
        for (var i = 0; i < sorted.Count; i++)
        {
            var cur = ActiveTab.Files.IndexOf(sorted[i]);
            if (cur != i) ActiveTab.Files.Move(cur, i);
        }
    }

    private void UpdateStatus()
    {
        var items = ActiveTab?.Files.Count ?? 0;
        StatusLeft = $"{items:N0} itens · {SelectedCount:N0} selecionados";
    }

    private async Task CheckUpdatesAsync(bool manual)
    {
        try
        {
            var current = typeof(MainViewModel).Assembly.GetName().Version ?? new Version(0, 0, 0);
            // canal beta durante o desenvolvimento
            Update = await _updates.CheckAsync(ReleaseChannel.Beta, current);
            if (manual && Update is null)
                MessageBox.Show("Você está na versão mais recente.", "MediaWorks",
                    MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) when (manual)
        {
            MessageBox.Show($"Falha ao verificar atualizações: {ex.Message}",
                "MediaWorks", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch { /* offline — ignora */ }
    }
}
