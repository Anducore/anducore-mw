using MediaWorks.Core.Catalog;
using MediaWorks.Core.Entities;
using MediaWorks.Core.Storage;
using MediaWorks.Core.Tasks;
using MediaWorks.Data;
using MediaWorks.Services.Thumbnails;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Services.Scanning;

/// <summary>
/// Digitaliza uma raiz de um volume: cria/atualiza pastas e arquivos no catálogo
/// e enfileira a geração de thumbnails.
/// </summary>
public class ScanService
{
    private readonly CatalogOptions? _options;
    private readonly DbContextOptions<CatalogContext>? _dbOptions;
    private readonly ThumbnailService _thumbs = new();

    public ScanService(CatalogOptions options) => _options = options;

    /// <summary>Construtor de teste: usa options diretas (ex.: EF InMemory).</summary>
    public ScanService(DbContextOptions<CatalogContext> dbOptions) => _dbOptions = dbOptions;

    private CatalogContext CreateContext()
        => _dbOptions is not null ? new(_dbOptions) : CatalogContextFactory.Create(_options!);

    /// <summary>
    /// Enfileira na task queue a digitalização recursiva de <paramref name="rootPath"/>.
    /// </summary>
    public TaskItem EnqueueScan(ITaskQueue queue, IStorageProvider storage,
        string rootPath, string? volumeLabel = null,
        VolumeKind kind = VolumeKind.Local, string? endpoint = null,
        string? credentialRef = null)
    {
        return queue.Enqueue($"Digitalizar pasta — {rootPath}", TaskKind.Scan, 0,
            async (task, ct) => await ScanAsync(storage, rootPath, volumeLabel,
                task, ct, kind, endpoint, credentialRef));
    }

    public async Task<CatalogVolume> ScanAsync(
        IStorageProvider storage, string rootPath, string? volumeLabel,
        TaskItem task, CancellationToken ct,
        VolumeKind kind = VolumeKind.Local, string? endpoint = null,
        string? credentialRef = null)
    {
        await using var ctx = CreateContext();

        var volume = await ctx.Volumes
            .Include(v => v.Folders)
            .FirstOrDefaultAsync(v => v.RootPath == rootPath && v.Kind == kind, ct);
        if (volume is null)
        {
            volume = new CatalogVolume
            {
                Kind = kind,
                Label = volumeLabel
                    ?? (Path.GetFileName(rootPath.TrimEnd('\\', '/')) is { Length: > 0 } n
                        ? n : rootPath),
                SerialOrEndpoint = endpoint ?? rootPath,
                RootPath = rootPath,
                CredentialRef = credentialRef
            };
            ctx.Volumes.Add(volume);
        }
        volume.IsOnline = true;
        volume.LastScanUtc = DateTime.UtcNow;
        if (credentialRef is not null) volume.CredentialRef = credentialRef;
        await ctx.SaveChangesAsync(ct);

        // Índice de pastas existentes por RelativePath
        var folders = await ctx.Folders
            .Where(f => f.VolumeId == volume.Id)
            .ToDictionaryAsync(f => f.RelativePath, ct);

        var queue = new Queue<(string abs, string rel, long? parentId)>();
        queue.Enqueue((rootPath, "", null));
        var scanned = 0;

        while (queue.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (abs, rel, parentId) = queue.Dequeue();

            // Pasta correspondente (inclui a raiz "", nomeada com o label do volume)
            if (!folders.TryGetValue(rel, out var folder))
            {
                folder = new CatalogFolder
                {
                    VolumeId = volume.Id,
                    ParentFolderId = parentId,
                    Name = rel.Length > 0 ? Path.GetFileName(abs) : volume.Label,
                    RelativePath = rel
                };
                ctx.Folders.Add(folder);
                await ctx.SaveChangesAsync(ct);
                folders[rel] = folder;
            }

            var dirEntries = new List<StorageEntry>();
            var fileEntries = new List<StorageEntry>();
            await foreach (var e in storage.EnumerateAsync(abs, ct))
                (e.Kind == StorageEntryKind.Directory ? dirEntries : fileEntries).Add(e);

            // Upsert de arquivos da pasta
            var fileIds = new List<long>();
            var existing = await ctx.Files
                .Where(f => f.FolderId == folder.Id)
                .ToDictionaryAsync(f => f.Name, ct);
            foreach (var fe in fileEntries)
            {
                if (existing.TryGetValue(fe.Name, out var fi))
                {
                    fi.Size = fe.Size;
                    fi.ModifiedUtc = fe.ModifiedUtc;
                    fi.Kind = FileKindClassifier.Classify(fe.Name);
                    fi.Extension = Path.GetExtension(fe.Name).TrimStart('.').ToLowerInvariant();
                }
                else
                {
                    fi = new FileItem
                    {
                        FolderId = folder.Id,
                        Name = fe.Name,
                        Extension = Path.GetExtension(fe.Name).TrimStart('.').ToLowerInvariant(),
                        Kind = FileKindClassifier.Classify(fe.Name),
                        Size = fe.Size,
                        CreatedUtc = fe.CreatedUtc,
                        ModifiedUtc = fe.ModifiedUtc
                    };
                    ctx.Files.Add(fi);
                }
                fileIds.Add(fi.Id);
            }
            await ctx.SaveChangesAsync(ct);

            // Remove do catálogo arquivos que sumiram do disco
            var gone = existing.Values.Where(f => !fileEntries.Any(e => e.Name == f.Name)).ToList();
            if (gone.Count > 0)
            {
                ctx.Files.RemoveRange(gone);
                await ctx.SaveChangesAsync(ct);
            }

            scanned += fileEntries.Count;
            task.TotalItems = scanned; // cresce conforme descobrimos pastas
            task.DoneItems = scanned;
            task.Detail = $"{scanned} arquivos · {abs}";

            foreach (var d in dirEntries)
            {
                var childRel = string.IsNullOrEmpty(rel) ? d.Name : rel + "/" + d.Name;
                queue.Enqueue((d.Path, childRel, folder.Id));
            }
        }

        task.Detail = $"{scanned} arquivos catalogados";
        return volume;
    }

    /// <summary>
    /// Remove do catálogo os arquivos cujo arquivo físico não existe mais
    /// ("verify missing"). Retorna quantos foram removidos.
    /// </summary>
    public async Task<int> RemoveMissingAsync(
        IStorageProvider storage, TaskItem task, CancellationToken ct,
        Func<CatalogVolume, Task<IStorageProvider?>>? resolveStorage = null)
    {
        await using var ctx = CreateContext();
        var files = await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .OrderBy(f => f.Id)
            .ToListAsync(ct);
        task.TotalItems = files.Count;
        task.DoneItems = 0;
        var gone = new List<FileItem>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var abs = Path.Combine(
                file.Folder.Volume.RootPath,
                file.Folder.RelativePath.Replace('/', Path.DirectorySeparatorChar),
                file.Name);
            try
            {
                var st = await StorageForAsync(file.Folder.Volume, storage, resolveStorage);
                var info = st is null ? null : await st.GetInfoAsync(abs, ct);
                if (info is null) gone.Add(file);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // erro de acesso conta como "presente" — não apaga por engano
            }
            task.DoneItems++;
            task.Detail = file.Name;
        }
        if (gone.Count > 0)
        {
            ctx.Files.RemoveRange(gone);
            await ctx.SaveChangesAsync(ct);
        }
        task.Detail = $"{gone.Count} arquivo(s) ausente(s) removidos do catálogo";
        return gone.Count;
    }

    /// <summary>Enfileira geração de thumbnails para arquivos de imagem sem thumb.</summary>
    public TaskItem EnqueueThumbnails(ITaskQueue queue, IStorageProvider storage)
    {
        return queue.Enqueue("Gerar thumbnails", TaskKind.Thumbnails, 0,
            async (task, ct) => await GenerateMissingAsync(storage, task, ct));
    }

    public async Task GenerateMissingAsync(
        IStorageProvider storage, TaskItem task, CancellationToken ct,
        Func<CatalogVolume, Task<IStorageProvider?>>? resolveStorage = null)
    {
        await using var ctx = CreateContext();

        var pending = await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.Thumbnail)
            .Where(f => f.Thumbnail == null &&
                   (f.Kind == FileKind.Image || f.Kind == FileKind.Raw ||
                    f.Kind == FileKind.Video || f.Kind == FileKind.Audio ||
                    f.Kind == FileKind.Document ||
                    f.Kind == FileKind.Vector || f.Kind == FileKind.Font ||
                    f.Kind == FileKind.Model3D))
            .OrderBy(f => f.Id)
            .ToListAsync(ct);

        task.TotalItems = pending.Count;
        task.DoneItems = 0;

        foreach (var file in pending)
        {
            ct.ThrowIfCancellationRequested();
            var abs = Path.Combine(
                file.Folder.Volume.RootPath,
                file.Folder.RelativePath.Replace('/', Path.DirectorySeparatorChar),
                file.Name);
            try
            {
                var st = await StorageForAsync(file.Folder.Volume, storage, resolveStorage);
                if (st is null) { task.DoneItems++; continue; }
                await using var s = await st.OpenReadAsync(abs, ct);
                var thumb = await _thumbs.GenerateAsync(ctx, file, s, ct);
                // FFmpeg (se disponível) cobre vídeo/áudio melhor que o shell
                if (thumb is null && file.Folder.Volume.Kind == VolumeKind.Local)
                    thumb = await FfmpegThumbnailService.TryGenerateAsync(
                        ctx, file, abs, ct);
                // Fallback: shell do Windows cobre vídeo/PDF/vetores etc.
                // (o novo Thumbnail vira entidade Added pelo fixup de navegação)
                if (thumb is null && file.Folder.Volume.Kind == VolumeKind.Local &&
                    OperatingSystem.IsWindows())
                    ShellThumbnailService.ApplyShellThumbnail(file, abs);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // arquivo inacessível/corrompido — segue para o próximo
            }
            task.DoneItems++;
            task.Detail = file.Name;
            if (task.DoneItems % 20 == 0)
                await ctx.SaveChangesAsync(ct);
        }
        await ctx.SaveChangesAsync(ct);
    }

    private readonly Dictionary<long, IStorageProvider?> _volStorage = new();

    /// <summary>Provider por volume: padrão local ou resolver (volumes remotos).</summary>
    private async Task<IStorageProvider?> StorageForAsync(
        CatalogVolume vol, IStorageProvider fallback,
        Func<CatalogVolume, Task<IStorageProvider?>>? resolve)
    {
        if (vol.Kind == VolumeKind.Local || resolve is null) return fallback;
        if (!_volStorage.TryGetValue(vol.Id, out var s))
            _volStorage[vol.Id] = s = await resolve(vol);
        return s;
    }

    /// <summary>Regera thumbnails dos arquivos dados (substitui os existentes).</summary>
    public async Task GenerateForAsync(IEnumerable<long> fileIds,
        IStorageProvider storage, TaskItem task, CancellationToken ct,
        Func<CatalogVolume, Task<IStorageProvider?>>? resolveStorage = null)
    {
        var ids = fileIds.ToList();
        await using var ctx = CreateContext();
        var files = await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.Thumbnail)
            .Where(f => ids.Contains(f.Id))
            .ToListAsync(ct);

        task.TotalItems = files.Count;
        task.DoneItems = 0;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var abs = Path.Combine(
                file.Folder.Volume.RootPath,
                file.Folder.RelativePath.Replace('/', Path.DirectorySeparatorChar),
                file.Name);
            try
            {
                if (file.Thumbnail is not null)
                {
                    ctx.Thumbnails.Remove(file.Thumbnail);
                    file.Thumbnail = null;
                    await ctx.SaveChangesAsync(ct);
                }
                var st = await StorageForAsync(file.Folder.Volume, storage, resolveStorage);
                if (st is null) { task.DoneItems++; continue; }
                await using var s = await st.OpenReadAsync(abs, ct);
                var thumb = await _thumbs.GenerateAsync(ctx, file, s, ct);
                if (thumb is null && file.Folder.Volume.Kind == VolumeKind.Local)
                    thumb = await FfmpegThumbnailService.TryGenerateAsync(
                        ctx, file, abs, ct);
                if (thumb is null && file.Folder.Volume.Kind == VolumeKind.Local &&
                    OperatingSystem.IsWindows())
                    ShellThumbnailService.ApplyShellThumbnail(file, abs);
            }
            catch (Exception) when (!ct.IsCancellationRequested) { }
            task.DoneItems++;
            task.Detail = file.Name;
            if (task.DoneItems % 20 == 0)
                await ctx.SaveChangesAsync(ct);
        }
        await ctx.SaveChangesAsync(ct);
    }
}
