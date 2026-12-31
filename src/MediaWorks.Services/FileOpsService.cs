using MediaWorks.Core.Storage;
using MediaWorks.Data;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Services;

/// <summary>Operações de arquivo sincronizando disco (via VFS) e catálogo.</summary>
public class FileOpsService
{
    private readonly CatalogOptions _options;
    private readonly DbContextOptions<CatalogContext>? _dbOptions;

    public FileOpsService(CatalogOptions options,
        DbContextOptions<CatalogContext>? dbOptions = null)
    {
        _options = options;
        _dbOptions = dbOptions;
    }

    private CatalogContext CreateContext()
        => _dbOptions is not null ? new CatalogContext(_dbOptions)
           : CatalogContextFactory.Create(_options);

    public static string AbsolutePath(Core.Entities.FileItem f) =>
        Path.Combine(
            f.Folder.Volume.RootPath,
            f.Folder.RelativePath.Replace('/', Path.DirectorySeparatorChar),
            f.Name);

    /// <summary>Renomeia arquivo no disco e no catálogo.</summary>
    public async Task RenameAsync(IStorageProvider storage, long fileId, string newName,
        CancellationToken ct = default)
    {
        if (!storage.CanWrite)
            throw new NotSupportedException("Provider não suporta escrita.");
        await using var ctx = CreateContext();
        var file = await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .FirstAsync(f => f.Id == fileId, ct);
        var oldPath = AbsolutePath(file);
        var newPath = Path.Combine(Path.GetDirectoryName(oldPath)!, newName);
        await storage.MoveAsync(oldPath, newPath, ct);
        file.Name = newName;
        file.Extension = Path.GetExtension(newName).TrimStart('.').ToLowerInvariant();
        file.Kind = Core.Catalog.FileKindClassifier.Classify(newName);
        await ctx.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Move ou copia arquivos para um diretório de destino no mesmo storage.
    /// No caso de move, atualiza o catálogo se o destino estiver catalogado;
    /// senão remove as linhas (re-scan do destino recria quando aplicável).
    /// </summary>
    public async Task<int> TransferAsync(IStorageProvider storage, IEnumerable<long> fileIds,
        string destDir, bool move, CancellationToken ct = default)
    {
        if (!storage.CanWrite)
            throw new NotSupportedException("Provider não suporta escrita.");
        await using var ctx = CreateContext();
        var files = await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Where(f => fileIds.Contains(f.Id))
            .ToListAsync(ct);

        // destino catalogado? (compara caminho absoluto do volume + pasta)
        var folders = await ctx.Folders.Include(f => f.Volume).ToListAsync(ct);
        var destFolder = folders.FirstOrDefault(f =>
            string.Equals(
                Path.Combine(f.Volume.RootPath,
                    f.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
                destDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));

        var done = 0;
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            var dest = Path.Combine(destDir, f.Name);
            try
            {
                if (move) await storage.MoveAsync(AbsolutePath(f), dest, ct);
                else await storage.CopyAsync(AbsolutePath(f), dest, ct);
                done++;
                if (move)
                {
                    if (destFolder is not null)
                        f.FolderId = destFolder.Id;
                    else
                        ctx.Files.Remove(f); // saiu do catálogo
                }
            }
            catch (IOException) { /* em uso/existe — pula */ }
            catch (UnauthorizedAccessException) { }
        }
        await ctx.SaveChangesAsync(ct);
        return done;
    }

    /// <summary>Exclui arquivos do disco e remove do catálogo.</summary>
    public async Task<int> DeleteAsync(IStorageProvider storage, IEnumerable<long> fileIds,
        CancellationToken ct = default)
    {
        if (!storage.CanWrite)
            throw new NotSupportedException("Provider não suporta escrita.");
        await using var ctx = CreateContext();
        var files = await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Where(f => fileIds.Contains(f.Id))
            .ToListAsync(ct);
        var removed = 0;
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await storage.DeleteAsync(AbsolutePath(f), ct);
                ctx.Files.Remove(f);
                removed++;
            }
            catch (IOException) { /* arquivo em uso/ausente — pula */ }
            catch (UnauthorizedAccessException) { }
        }
        await ctx.SaveChangesAsync(ct);
        return removed;
    }
}
