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

    public CatalogService()
    {
        Options = LoadLastCatalog();
    }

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
        await using var ctx = CatalogContextFactory.Create(Options);
        return await ctx.Volumes
            .Include(v => v.Folders.Where(f => f.ParentFolderId == null))
            .ToListAsync(ct);
    }

    public async Task<List<CatalogFolder>> GetChildFoldersAsync(long folderId, CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CatalogContextFactory.Create(Options);
        return await ctx.Folders
            .Where(f => f.ParentFolderId == folderId)
            .OrderBy(f => f.Name)
            .ToListAsync(ct);
    }

    public async Task<List<FileItem>> GetFilesAsync(long folderId, CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CatalogContextFactory.Create(Options);
        return await ctx.Files
            .Include(f => f.Thumbnail)
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.FileKeywords).ThenInclude(fk => fk.Keyword)
            .Where(f => f.FolderId == folderId)
            .OrderBy(f => f.Name)
            .ToListAsync(ct);
    }
}
