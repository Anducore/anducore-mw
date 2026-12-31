using MediaWorks.Core.Entities;
using MediaWorks.Core.Tasks;
using MediaWorks.Data;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Services.Migration;

/// <summary>
/// Migra um catálogo inteiro entre providers (ex.: LocalDB → PostgreSQL).
/// Copia volumes, pastas, arquivos (+thumbnails, anotações), keywords,
/// galerias, campos de usuário e buscas salvas — remapeando todos os IDs.
/// Streaming em lotes; o catálogo de destino deve estar criado (EnsureCreated).
/// </summary>
public sealed class CatalogMigrationService
{
    private const int BatchSize = 500;

    // SQL Server devolve DateTime com Kind=Unspecified; o Npgsql exige Utc
    // para timestamptz. Os valores já são UTC — só re-marca o Kind.
    private static DateTime Utc(DateTime d)
        => d.Kind == DateTimeKind.Utc ? d : DateTime.SpecifyKind(d, DateTimeKind.Utc);

    private static DateTime? Utc(DateTime? d)
        => d is null ? null : Utc(d.Value);

    public TaskItem Enqueue(ITaskQueue queue,
        CatalogOptions source, CatalogOptions target)
        => queue.Enqueue($"Migrar catálogo → {target.Provider}",
            TaskKind.Export, 0,
            async (task, ct) => await MigrateAsync(source, target, task, ct));

    /// <summary>Migra entre providers reais.</summary>
    public async Task MigrateAsync(CatalogOptions source, CatalogOptions target,
        TaskItem task, CancellationToken ct)
    {
        // garante que a fonte tem o schema atual (patches idempotentes)
        await CatalogContextFactory.EnsureCreatedAsync(source, ct);
        await MigrateAsync(CatalogContextFactory.BuildOptions(source),
            CatalogContextFactory.BuildOptions(target), task, ct);
    }

    /// <summary>Migra entre contextos prontos (testes InMemory).</summary>
    public async Task MigrateAsync(DbContextOptions<CatalogContext> srcOpts,
        DbContextOptions<CatalogContext> dstOpts,
        TaskItem task, CancellationToken ct)
    {
        await using var src = new CatalogContext(srcOpts);
        await using var dst = new CatalogContext(dstOpts);
        dst.ChangeTracker.AutoDetectChangesEnabled = false;

        // ---- Volumes ----
        task.Detail = "Copiando volumes…";
        var volMap = new Dictionary<long, CatalogVolume>();
        await foreach (var v in src.Volumes.AsNoTracking().AsAsyncEnumerable()
            .WithCancellation(ct))
        {
            var nv = new CatalogVolume
            {
                Kind = v.Kind, Label = v.Label, SerialOrEndpoint = v.SerialOrEndpoint,
                RootPath = v.RootPath, CredentialRef = v.CredentialRef,
                IsOnline = v.IsOnline, CreatedUtc = Utc(v.CreatedUtc),
                LastScanUtc = Utc(v.LastScanUtc)
            };
            dst.Volumes.Add(nv);
            volMap[v.Id] = nv;
        }
        await dst.SaveChangesAsync(ct);

        // ---- Pastas (todas em memória — poucas milhares) ----
        task.Detail = "Copiando pastas…";
        var folders = await src.Folders.AsNoTracking()
            .OrderBy(f => f.RelativePath.Length).ToListAsync(ct);
        var folderMap = new Dictionary<long, CatalogFolder>();
        // pais primeiro (RelativePath mais curto), ligados via navegação
        foreach (var f in folders)
        {
            var nf = new CatalogFolder
            {
                VolumeId = volMap[f.VolumeId].Id,
                Name = f.Name, RelativePath = f.RelativePath,
                ModifiedUtc = Utc(f.ModifiedUtc),
                Parent = f.ParentFolderId is long pid && folderMap.TryGetValue(pid, out var p)
                    ? p : null
            };
            dst.Folders.Add(nf);
            folderMap[f.Id] = nf;
        }
        await dst.SaveChangesAsync(ct);

        // ---- Arquivos + thumbs + anotações (stream em lotes) ----
        var total = await src.Files.CountAsync(ct);
        task.TotalItems = total;
        var fileMap = new Dictionary<long, FileItem>((int)Math.Min(total, int.MaxValue));
        var batch = new List<FileItem>(BatchSize);
        await foreach (var f in src.Files.AsNoTracking()
            .Include(f => f.Thumbnail).Include(f => f.Annotation)
            .AsAsyncEnumerable().WithCancellation(ct))
        {
            var nf = new FileItem
            {
                FolderId = folderMap[f.FolderId].Id,
                Name = f.Name, Extension = f.Extension, Kind = f.Kind,
                Size = f.Size, Width = f.Width, Height = f.Height,
                CreatedUtc = Utc(f.CreatedUtc), ModifiedUtc = Utc(f.ModifiedUtc),
                Rating = f.Rating, ColorLabel = f.ColorLabel, Flag = f.Flag,
                ContentHash = f.ContentHash, MetadataJson = f.MetadataJson,
                EmbeddingJson = f.EmbeddingJson,
            };
            if (f.Thumbnail is not null)
                nf.Thumbnail = new Thumbnail
                {
                    Width = f.Thumbnail.Width, Height = f.Thumbnail.Height,
                    MimeType = f.Thumbnail.MimeType, Data = f.Thumbnail.Data,
                    PHash = f.Thumbnail.PHash, AvgColor = f.Thumbnail.AvgColor,
                    CreatedUtc = Utc(f.Thumbnail.CreatedUtc)
                };
            if (f.Annotation is not null)
                nf.Annotation = new Annotation { Text = f.Annotation.Text };
            batch.Add(nf);
            fileMap[f.Id] = nf;
            if (batch.Count >= BatchSize)
            {
                dst.Files.AddRange(batch);
                await dst.SaveChangesAsync(ct);
                batch.Clear();
                dst.ChangeTracker.Clear();
            }
            task.DoneItems++;
            task.Detail = $"Arquivos: {task.DoneItems:N0}/{total:N0}";
        }
        if (batch.Count > 0)
        { dst.Files.AddRange(batch); await dst.SaveChangesAsync(ct); batch.Clear(); }
        dst.ChangeTracker.Clear();

        // ---- Keywords + vínculos ----
        task.Detail = "Copiando keywords…";
        var kwMap = new Dictionary<string, Keyword>(StringComparer.OrdinalIgnoreCase);
        var srcKws = await src.Keywords.AsNoTracking().ToListAsync(ct);
        foreach (var k in srcKws)
        {
            var nk = new Keyword { Name = k.Name };
            dst.Keywords.Add(nk);
            kwMap[k.Name] = nk;
        }
        await dst.SaveChangesAsync(ct);
        var kwId = srcKws.ToDictionary(k => k.Id, k => kwMap[k.Name].Id);
        var links = new List<FileKeyword>(BatchSize);
        await foreach (var fk in src.FileKeywords.AsNoTracking()
            .AsAsyncEnumerable().WithCancellation(ct))
        {
            if (fileMap.TryGetValue(fk.FileItemId, out var nf) &&
                kwId.TryGetValue(fk.KeywordId, out var kid))
                links.Add(new FileKeyword { FileItemId = nf.Id, KeywordId = kid });
            if (links.Count >= BatchSize)
            { dst.FileKeywords.AddRange(links); await dst.SaveChangesAsync(ct); links.Clear(); }
        }
        dst.FileKeywords.AddRange(links);
        await dst.SaveChangesAsync(ct);

        // ---- Galerias ----
        task.Detail = "Copiando galerias…";
        await foreach (var g in src.Galleries.AsNoTracking()
            .Include(g => g.Items).AsAsyncEnumerable().WithCancellation(ct))
        {
            var ng = new Gallery
            { Name = g.Name, Description = g.Description, RuleJson = g.RuleJson };
            dst.Galleries.Add(ng);
            await dst.SaveChangesAsync(ct);
            var items = g.Items.OrderBy(i => i.SortOrder)
                .Where(i => fileMap.ContainsKey(i.FileItemId))
                .Select(i => new GalleryItem
                {
                    GalleryId = ng.Id,
                    FileItemId = fileMap[i.FileItemId].Id,
                    SortOrder = i.SortOrder
                }).ToList();
            dst.GalleryItems.AddRange(items);
        }
        await dst.SaveChangesAsync(ct);

        // ---- Campos de usuário + valores ----
        task.Detail = "Copiando campos de usuário…";
        var ufMap = new Dictionary<long, UserField>();
        await foreach (var u in src.UserFields.AsNoTracking()
            .AsAsyncEnumerable().WithCancellation(ct))
        {
            var nu = new UserField { Name = u.Name, DataType = u.DataType };
            dst.UserFields.Add(nu);
            ufMap[u.Id] = nu;
        }
        await dst.SaveChangesAsync(ct);
        var vals = new List<FileFieldValue>(BatchSize);
        await foreach (var v in src.FileFieldValues.AsNoTracking()
            .AsAsyncEnumerable().WithCancellation(ct))
        {
            if (ufMap.TryGetValue(v.UserFieldId, out var uf) &&
                fileMap.TryGetValue(v.FileItemId, out var nf))
                vals.Add(new FileFieldValue
                { UserFieldId = uf.Id, FileItemId = nf.Id, Value = v.Value });
            if (vals.Count >= BatchSize)
            { dst.FileFieldValues.AddRange(vals); await dst.SaveChangesAsync(ct); vals.Clear(); }
        }
        dst.FileFieldValues.AddRange(vals);
        await dst.SaveChangesAsync(ct);

        // ---- Buscas salvas ----
        await foreach (var s in src.SavedSearches.AsNoTracking()
            .AsAsyncEnumerable().WithCancellation(ct))
            dst.SavedSearches.Add(new SavedSearch
            { Name = s.Name, CriteriaJson = s.CriteriaJson, CreatedUtc = Utc(s.CreatedUtc) });
        await dst.SaveChangesAsync(ct);

        task.Detail = $"Migração concluída: {total:N0} arquivos, " +
                      $"{folderMap.Count:N0} pastas, {volMap.Count} volumes";
    }
}
