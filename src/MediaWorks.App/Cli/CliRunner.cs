using System.IO;
using System.Runtime.InteropServices;
using MediaWorks.Services;
using MediaWorks.Services.Scanning;
using MediaWorks.Services.Tasks;

namespace MediaWorks.App.Cli;

/// <summary>
/// Modo headless: mediaworks.exe scan|thumb|stats|find|export …
/// Anexa ao console do chamador quando possível (app é GUI subsystem).
/// </summary>
public static class CliRunner
{
    [DllImport("kernel32.dll")] private static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll")] private static extern bool AllocConsole();
    private const uint ATTACH_PARENT_PROCESS = 0xFFFFFFFF;

    private static void EnsureConsole()
    {
        if (!AttachConsole(ATTACH_PARENT_PROCESS)) AllocConsole();
    }

    private static void Out(string s) => Console.WriteLine(s);

    /// <summary>Executa o comando CLI; retorna o exit code.</summary>
    public static async Task<int> RunAsync(string[] args)
    {
        EnsureConsole();
        var cmd = args[0].ToLowerInvariant();
        var catalog = new CatalogService();
        if (catalog.Options is null)
        {
            Out("Nenhum catálogo configurado — abra o MediaWorks e crie um catálogo primeiro.");
            return 2;
        }
        if (!await catalog.OpenAsync(catalog.Options))
        {
            Out($"Falha ao conectar no catálogo ({catalog.Options.Provider}).");
            return 2;
        }

        switch (cmd)
        {
            case "scan":
                return await ScanAsync(args, catalog);
            case "thumb":
            case "thumbs":
                return await ThumbsAsync(catalog);
            case "stats":
                return await StatsAsync(catalog);
            case "find":
            case "search":
                return await FindAsync(args, catalog);
            case "export":
                return await ExportAsync(args, catalog);
            default:
                Out("""
                    MediaWorks CLI — comandos:
                      scan <pasta>          digitaliza pasta para o catálogo
                      thumb                 gera thumbnails pendentes
                      stats                 contagens do catálogo
                      find <termo>          busca arquivos por nome/keyword/anotação
                      export <dir> [nome]   exporta tudo (ou a galeria 'nome') como galeria web
                    """);
                return cmd is "help" or "--help" or "-h" or "/?" ? 0 : 2;
        }
    }

    private static async Task<int> ScanAsync(string[] args, CatalogService catalog)
    {
        if (args.Length < 2) { Out("uso: mediaworks scan <pasta>"); return 2; }
        var path = Path.GetFullPath(args[1]);
        if (!Directory.Exists(path)) { Out($"pasta não existe: {path}"); return 2; }

        using var queue = new TaskQueue(workers: 2);
        var scan = new ScanService(catalog.Options!);
        var task = scan.EnqueueScan(queue, catalog.LocalStorage, path);
        var last = "";
        while (task.Status is Core.Entities.TaskStatus.Queued or Core.Entities.TaskStatus.Running)
        {
            if (task.Detail is { } d && d != last) { Out($"  {d}"); last = d; }
            await Task.Delay(500);
        }
        Out(task.Status == Core.Entities.TaskStatus.Completed
            ? $"Scan concluído: {task.DoneItems} arquivos."
            : $"Scan falhou: {task.Error}");
        return task.Status == Core.Entities.TaskStatus.Completed ? 0 : 1;
    }

    private static async Task<int> ThumbsAsync(CatalogService catalog)
    {
        using var queue = new TaskQueue(workers: 2);
        var scan = new ScanService(catalog.Options!);
        var task = scan.EnqueueThumbnails(queue, catalog.LocalStorage);
        while (task.Status is Core.Entities.TaskStatus.Queued or Core.Entities.TaskStatus.Running)
            await Task.Delay(500);
        Out($"Thumbnails: {task.DoneItems} gerados.");
        return 0;
    }

    private static async Task<int> StatsAsync(CatalogService catalog)
    {
        var vols = await catalog.GetVolumesAsync();
        Out($"Volumes: {vols.Count}");
        foreach (var v in vols)
            Out($"  [{v.Kind}] {v.Label} — {v.RootPath}");
        Out($"Galerias: {(await catalog.GetGalleriesAsync()).Count}");
        Out($"Keywords: {(await catalog.GetKeywordsAsync()).Count}");
        return 0;
    }

    private static async Task<int> FindAsync(string[] args, CatalogService catalog)
    {
        if (args.Length < 2) { Out("uso: mediaworks find <termo>"); return 2; }
        var files = await catalog.SearchFilesAsync(args[1]);
        foreach (var f in files.Take(200))
            Out($"{f.Folder?.Volume?.RootPath}\\{f.Folder?.RelativePath}\\{f.Name}");
        Out($"— {files.Count} resultado(s)");
        return 0;
    }

    private static async Task<int> ExportAsync(string[] args, CatalogService catalog)
    {
        if (args.Length < 2) { Out("uso: mediaworks export <dir> [galeria]"); return 2; }
        var outDir = Path.GetFullPath(args[1]);
        List<Core.Entities.FileItem> files;
        string title;
        if (args.Length >= 3)
        {
            var gal = (await catalog.GetGalleriesAsync())
                .FirstOrDefault(g => g.Name.Equals(args[2], StringComparison.OrdinalIgnoreCase));
            if (gal is null) { Out($"galeria '{args[2]}' não encontrada"); return 2; }
            files = await catalog.GetGalleryFilesAsync(gal.Id);
            title = gal.Name;
        }
        else
        {
            files = await catalog.SearchFilesAsync("");
            title = "MediaWorks";
        }
        if (files.Count == 0) { Out("nada para exportar"); return 0; }

        var storage = catalog.LocalStorage;
        var tuples = files.Select(f => (
            f, (byte[]?)f.Thumbnail?.Data,
            (Func<CancellationToken, Task<Stream>>)(ct =>
                storage.OpenReadAsync(FileOpsService.AbsolutePath(f), ct)))).ToList();
        var index = await new WebGalleryService().ExportAsync(tuples, outDir, title);
        Out($"Galeria exportada: {index} ({files.Count} itens)");
        return 0;
    }
}
