using MediaWorks.Core.Storage;
using MediaWorks.Data;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Services;

/// <summary>Operações de arquivo sincronizando disco (via VFS) e catálogo.</summary>
public class FileOpsService
{
    private readonly CatalogOptions _options;

    public FileOpsService(CatalogOptions options) => _options = options;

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
        await using var ctx = CatalogContextFactory.Create(_options);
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

    /// <summary>Exclui arquivos do disco e remove do catálogo.</summary>
    public async Task<int> DeleteAsync(IStorageProvider storage, IEnumerable<long> fileIds,
        CancellationToken ct = default)
    {
        if (!storage.CanWrite)
            throw new NotSupportedException("Provider não suporta escrita.");
        await using var ctx = CatalogContextFactory.Create(_options);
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
