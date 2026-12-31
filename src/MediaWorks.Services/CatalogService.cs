using System.Text.Json;
using MediaWorks.Core.Entities;
using MediaWorks.Core.Storage;
using MediaWorks.Data;
using MediaWorks.Storage.Local;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Services;

/// <summary>
/// Estado do catálogo aberto + operações de alto nível (criar/abrir catálogo,
/// registrar volumes). Persiste a última conexão em settings.json.
/// </summary>
public class CatalogService
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MediaWorks", "settings.json");

    public CatalogOptions? Options { get; private set; }

    public bool IsOpen => Options is not null;

    public IStorageProvider LocalStorage { get; } = new LocalStorageProvider();

    /// <summary>Opção de provider exibida na UI de "Novo catálogo".</summary>
    public sealed record CatalogProviderOption(
        CatalogProvider Provider, string Label, string SampleConnection);

    /// <summary>Provedores de banco disponíveis na UI de "Novo catálogo".</summary>
    public static IReadOnlyList<CatalogProviderOption> AvailableProviders { get; } =
    [
        new(CatalogProvider.SqlServer, "SQL Server LocalDB (local)",
            @"Server=(localdb)\MSSQLLocalDB;Database=MediaWorks;Integrated Security=true"),
        new(CatalogProvider.SqlServer, "SQL Server",
            @"Server=meu-servidor;Database=MediaWorks;User Id=usuario;Password=senha;Encrypt=true"),
        new(CatalogProvider.PostgreSql, "PostgreSQL",
            @"Host=localhost;Database=mediaworks;Username=usuario;Password=senha"),
    ];

    private readonly DbContextOptions<CatalogContext>? _dbOptions;

    public CatalogService()
    {
        Options = LoadLastCatalog();
    }

    /// <summary>Seam de teste: usa opções de contexto prontas (ex.: EF InMemory).</summary>
    public CatalogService(DbContextOptions<CatalogContext> dbOptions)
    {
        _dbOptions = dbOptions;
        Options = new CatalogOptions(CatalogProvider.InMemory, "in-memory");
    }

    private CatalogContext CreateContext()
        => _dbOptions is not null ? new CatalogContext(_dbOptions)
           : CatalogContextFactory.Create(Options!);

    private static CatalogOptions? LoadLastCatalog()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return null;
            var json = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(SettingsPath));
            if (json.TryGetProperty("catalog", out var c))
                return new CatalogOptions(
                    (CatalogProvider)c.GetProperty("provider").GetInt32(),
                    c.GetProperty("connectionString").GetString()!);
        }
        catch { /* settings corrompido — ignora */ }
        return null;
    }

    private void SaveLastCatalog()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        var json = JsonSerializer.Serialize(new
        {
            catalog = Options is null ? null : new
            {
                provider = (int)Options.Provider,
                connectionString = Options.ConnectionString
            }
        });
        File.WriteAllText(SettingsPath, json);
    }

    /// <summary>Abre um catálogo existente.</summary>
    public async Task<bool> OpenAsync(CatalogOptions options, CancellationToken ct = default)
    {
        if (!await CatalogContextFactory.CanConnectAsync(options, ct))
            return false;
        Options = options;
        SaveLastCatalog();
        return true;
    }

    /// <summary>Cria um catálogo novo (schema) e o abre.</summary>
    public async Task CreateAsync(CatalogOptions options, CancellationToken ct = default)
    {
        await CatalogContextFactory.EnsureCreatedAsync(options, ct);
        Options = options;
        SaveLastCatalog();
    }

    public void Close()
    {
        Options = null;
        SaveLastCatalog();
    }

    public async Task<List<CatalogVolume>> GetVolumesAsync(CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.Volumes
            .Include(v => v.Folders.Where(f => f.ParentFolderId == null))
            .ToListAsync(ct);
    }

    public async Task<List<CatalogFolder>> GetChildFoldersAsync(long folderId, CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.Folders
            .Where(f => f.ParentFolderId == folderId)
            .OrderBy(f => f.Name)
            .ToListAsync(ct);
    }

    // ---------- Organização (rating, keywords, anotações) ----------

    public async Task SetRatingAsync(IEnumerable<long> fileIds, byte rating, CancellationToken ct = default)
    {
        if (Options is null) return;
        await using var ctx = CreateContext();
        var files = await ctx.Files.Where(f => fileIds.Contains(f.Id)).ToListAsync(ct);
        foreach (var f in files) f.Rating = rating;
        await ctx.SaveChangesAsync(ct);
    }

    public async Task<string?> GetAnnotationAsync(long fileId, CancellationToken ct = default)
    {
        if (Options is null) return null;
        await using var ctx = CreateContext();
        return await ctx.Annotations.Where(a => a.FileItemId == fileId)
            .Select(a => a.Text).FirstOrDefaultAsync(ct);
    }

    public async Task SetAnnotationAsync(long fileId, string text, CancellationToken ct = default)
    {
        if (Options is null) return;
        await using var ctx = CreateContext();
        var ann = await ctx.Annotations.FirstOrDefaultAsync(a => a.FileItemId == fileId, ct);
        if (ann is null)
        {
            ann = new Annotation { FileItemId = fileId, Text = text };
            ctx.Annotations.Add(ann);
        }
        else ann.Text = text;
        ann.ModifiedUtc = DateTime.UtcNow;
        await ctx.SaveChangesAsync(ct);
    }

    public async Task<List<Keyword>> GetKeywordsAsync(CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.Keywords.OrderBy(k => k.Name).ToListAsync(ct);
    }

    /// <summary>Atribui keywords (cria as inexistentes) a arquivos.</summary>
    public async Task AddKeywordsAsync(IEnumerable<long> fileIds, IEnumerable<string> names,
        CancellationToken ct = default)
    {
        if (Options is null) return;
        var wanted = names.Select(n => n.Trim().ToLowerInvariant())
            .Where(n => n.Length > 0).Distinct().ToList();
        if (wanted.Count == 0) return;

        await using var ctx = CreateContext();
        var existing = await ctx.Keywords.Where(k => wanted.Contains(k.Name)).ToListAsync(ct);
        foreach (var n in wanted.Where(w => !existing.Any(k => k.Name == w)))
        {
            var kw = new Keyword { Name = n };
            ctx.Keywords.Add(kw);
            existing.Add(kw);
        }
        await ctx.SaveChangesAsync(ct);

        var ids = fileIds.ToList();
        var existingLinks = await ctx.FileKeywords
            .Where(fk => ids.Contains(fk.FileItemId))
            .Select(fk => new { fk.FileItemId, fk.KeywordId })
            .ToListAsync(ct);
        foreach (var fileId in ids)
            foreach (var kw in existing)
                if (!existingLinks.Any(l => l.FileItemId == fileId && l.KeywordId == kw.Id))
                    ctx.FileKeywords.Add(new FileKeyword { FileItemId = fileId, KeywordId = kw.Id });
        await ctx.SaveChangesAsync(ct);
    }

    /// <summary>Busca global: nome/extensão do arquivo, keywords e anotações.</summary>
    public async Task<List<FileItem>> SearchFilesAsync(string term, CancellationToken ct = default)
    {
        if (Options is null) return [];
        term = term.Trim();
        if (term.Length == 0) return [];
        await using var ctx = CreateContext();
        var files = await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Where(f => f.Name.Contains(term)
                || f.FileKeywords.Any(fk => fk.Keyword.Name.Contains(term))
                || ctx.Annotations.Any(a => a.FileItemId == f.Id && a.Text.Contains(term)))
            .OrderBy(f => f.Name)
            .Take(2000)
            .ToListAsync(ct);
        return files;
    }

    public async Task<List<FileItem>> GetFilesAsync(long folderId, CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.Files
            .Include(f => f.Thumbnail)
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.FileKeywords).ThenInclude(fk => fk.Keyword)
            .Where(f => f.FolderId == folderId)
            .OrderBy(f => f.Name)
            .ToListAsync(ct);
    }
}
