using MediaWorks.Core.AI;
using MediaWorks.Core.Tasks;
using MediaWorks.Data;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Services.Ai;

/// <summary>
/// Operações de IA em lote sobre o catálogo: auto-tag (keywords sugeridas),
/// geração de embeddings (busca semântica) e score NSFW em metadados.
/// Só executa quando o usuário ativou um provider — tudo via fila de tarefas.
/// </summary>
public sealed class AiBatchService
{
    private readonly CatalogOptions? _options;
    private readonly DbContextOptions<CatalogContext>? _dbOptions;
    private readonly IAiProvider _provider;
    /// <summary>Abre o arquivo físico (local/remoto) — resolvido pelo chamador.</summary>
    private readonly Func<Core.Entities.FileItem, Task<byte[]?>> _readFile;

    public AiBatchService(CatalogOptions options, IAiProvider provider,
        Func<Core.Entities.FileItem, Task<byte[]?>> readFile)
    {
        _options = options;
        _provider = provider;
        _readFile = readFile;
    }

    /// <summary>Construtor de teste (InMemory).</summary>
    public AiBatchService(DbContextOptions<CatalogContext> dbOptions, IAiProvider provider,
        Func<Core.Entities.FileItem, Task<byte[]?>> readFile)
    {
        _dbOptions = dbOptions;
        _provider = provider;
        _readFile = readFile;
    }

    private CatalogContext CreateContext() =>
        _dbOptions is not null ? new CatalogContext(_dbOptions)
            : CatalogContextFactory.Create(_options!);

    /// <summary>Sugere keywords via IA e aplica ao arquivo.</summary>
    public async Task AutoTagAsync(CatalogService catalog, long fileId, CancellationToken ct)
    {
        var file = await LoadFileAsync(fileId, ct);
        var bytes = file is null ? null : await _readFile(file);
        if (bytes is null) return;
        var tags = await _provider.SuggestTagsAsync(bytes, 8, ct);
        if (tags.Count > 0)
            await catalog.AddKeywordsAsync([fileId], tags, ct);
    }

    /// <summary>Gera/atualiza o embedding do arquivo (busca semântica).</summary>
    public async Task<bool> EmbedFileAsync(long fileId, CancellationToken ct)
    {
        var file = await LoadFileAsync(fileId, ct);
        var bytes = file is null ? null : await _readFile(file);
        if (bytes is null) return false;
        var emb = await _provider.EmbedImageAsync(bytes, ct);
        if (emb is null) return false;
        var json = System.Text.Json.JsonSerializer.Serialize(emb);
        await using var ctx = CreateContext();
        var f = await ctx.Files.FindAsync([fileId], ct);
        if (f is null) return false;
        f.EmbeddingJson = json;
        await ctx.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Grava score NSFW (0..1) nos metadados do arquivo.</summary>
    public async Task<double?> NsfwScanAsync(long fileId, CancellationToken ct)
    {
        var file = await LoadFileAsync(fileId, ct);
        var bytes = file is null ? null : await _readFile(file);
        if (bytes is null) return null;
        var score = await _provider.NsfwScoreAsync(bytes, ct);
        await using var ctx = CreateContext();
        var f = await ctx.Files.FindAsync([fileId], ct);
        if (f is null) return null;
        var meta = string.IsNullOrEmpty(f.MetadataJson)
            ? new Dictionary<string, string>()
            : System.Text.Json.JsonSerializer
                .Deserialize<Dictionary<string, string>>(f.MetadataJson) ?? new();
        meta["nsfw"] = score.ToString("0.###",
            System.Globalization.CultureInfo.InvariantCulture);
        f.MetadataJson = System.Text.Json.JsonSerializer.Serialize(meta);
        await ctx.SaveChangesAsync(ct);
        return score;
    }

    /// <summary>Detecta rostos e grava caixas (JSON) nos metadados do arquivo.</summary>
    public async Task<int> DetectFacesAsync(long fileId, CancellationToken ct)
    {
        var file = await LoadFileAsync(fileId, ct);
        var bytes = file is null ? null : await _readFile(file);
        if (bytes is null) return 0;
        var faces = await _provider.DetectFacesAsync(bytes, ct);
        await using var ctx = CreateContext();
        var f = await ctx.Files.FindAsync([fileId], ct);
        if (f is null) return 0;
        var meta = string.IsNullOrEmpty(f.MetadataJson)
            ? new Dictionary<string, string>()
            : System.Text.Json.JsonSerializer
                .Deserialize<Dictionary<string, string>>(f.MetadataJson) ?? new();
        if (faces.Count > 0)
            meta["faces"] = System.Text.Json.JsonSerializer.Serialize(faces);
        else
            meta.Remove("faces");
        meta["facesCount"] = faces.Count.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        f.MetadataJson = System.Text.Json.JsonSerializer.Serialize(meta);
        await ctx.SaveChangesAsync(ct);
        return faces.Count;
    }

    private async Task<Core.Entities.FileItem?> LoadFileAsync(long id, CancellationToken ct)
    {
        await using var ctx = CreateContext();
        return await ctx.Files.Include(f => f.Folder).ThenInclude(f => f.Volume)
            .FirstOrDefaultAsync(f => f.Id == id, ct);
    }
}
