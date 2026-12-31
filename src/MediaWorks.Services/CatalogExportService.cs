using System.Text.Json;
using MediaWorks.Data;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Services;

/// <summary>
/// Exporta o catálogo inteiro para JSON portável (backup/interoperabilidade).
/// Não inclui os bytes dos thumbnails — apenas metadados e organização.
/// </summary>
public class CatalogExportService
{
    private readonly CatalogOptions? _options;
    private readonly DbContextOptions<CatalogContext>? _testOptions;

    public CatalogExportService(CatalogOptions? options) => _options = options;

    /// <summary>Construtor de teste.</summary>
    public CatalogExportService(DbContextOptions<CatalogContext> options)
        => _testOptions = options;

    public async Task ExportJsonAsync(string path, CancellationToken ct = default)
    {
        if (_options is null && _testOptions is null) return;
        await using var ctx = new CatalogContext(
            _testOptions ?? CatalogContextFactory.BuildOptions(_options!));

        var volumes = await ctx.Volumes.AsNoTracking().ToListAsync(ct);
        var folders = await ctx.Folders.AsNoTracking().ToListAsync(ct);
        var files = await ctx.Files.AsNoTracking()
            .Include(f => f.Thumbnail)
            .Include(f => f.Annotation)
            .Include(f => f.FileKeywords).ThenInclude(fk => fk.Keyword)
            .Include(f => f.FieldValues).ThenInclude(v => v.UserField)
            .ToListAsync(ct);
        var galleries = await ctx.Galleries.AsNoTracking().Include(g => g.Items).ToListAsync(ct);
        var searches = await ctx.SavedSearches.AsNoTracking().ToListAsync(ct);
        var fields = await ctx.UserFields.AsNoTracking().ToListAsync(ct);

        var doc = new
        {
            app = "MediaWorks",
            format = 1,
            exportedUtc = DateTime.UtcNow,
            volumes = volumes.Select(v => new
            {
                v.Id, kind = v.Kind.ToString(), v.Label, v.SerialOrEndpoint,
                v.RootPath, v.IsOnline, v.LastScanUtc
            }),
            folders = folders.Select(f => new
            {
                f.Id, f.VolumeId, f.ParentFolderId, f.Name, f.RelativePath
            }),
            files = files.Select(f => new
            {
                f.Id, f.FolderId, f.Name, f.Extension,
                kind = f.Kind.ToString(), f.Size, f.Width, f.Height,
                f.CreatedUtc, f.ModifiedUtc, f.Rating, f.ColorLabel, f.Flag,
                f.ContentHash, f.MetadataJson,
                pHash = f.Thumbnail?.PHash?.ToString(),
                avgColor = f.Thumbnail?.AvgColor,
                annotation = f.Annotation?.Text,
                keywords = f.FileKeywords.Select(k => k.Keyword.Name).ToArray(),
                fields = f.FieldValues.ToDictionary(v => v.UserField.Name, v => v.Value),
            }),
            galleries = galleries.Select(g => new
            {
                g.Id, g.Name, g.Description, g.RuleJson,
                items = g.Items.OrderBy(i => i.SortOrder).Select(i => i.FileItemId)
            }),
            savedSearches = searches.Select(s => new { s.Id, s.Name, s.CriteriaJson }),
            userFields = fields.Select(u => new { u.Id, u.Name, u.DataType }),
        };

        await using var fs = File.Create(path);
        await JsonSerializer.SerializeAsync(fs, doc,
            new JsonSerializerOptions { WriteIndented = true }, ct);
    }
}
