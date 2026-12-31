using JetDatabaseReader;
using MediaWorks.Core.Catalog;
using MediaWorks.Core.Entities;
using MediaWorks.Core.Tasks;
using MediaWorks.Data;
using MediaWorks.Services.Thumbnails;

namespace MediaWorks.Services.Import;

/// <summary>
/// Importador de catálogos ThumbsPlus (.tpdb8 / Jet 4.0 MDB) — migra volumes,
/// pastas, arquivos, thumbnails (base64), keywords, anotações, galerias,
/// campos de usuário e buscas salvas para o catálogo MediaWorks.
/// Usa JetDatabaseReader gerenciado — não requer OLE DB nem Access instalado.
/// </summary>
public class ThumbsPlusImportService
{
    private const int BatchSize = 1000;

    public TaskItem EnqueueImport(ITaskQueue queue, CatalogOptions options, string tpdbPath)
        => queue.Enqueue($"Importar catálogo ThumbsPlus — {Path.GetFileName(tpdbPath)}",
            TaskKind.Import, 0,
            async (task, ct) => await ImportAsync(options, tpdbPath, task, ct));

    /// <summary>Importa um catálogo .tpdb8 completo para o catálogo aberto.</summary>
    public async Task ImportAsync(CatalogOptions options, string tpdbPath,
        TaskItem task, CancellationToken ct)
    {
        using var db = AccessReader.Open(tpdbPath,
            new AccessReaderOptions { FileAccess = FileAccess.Read });
        await using var ctx = CatalogContextFactory.Create(options);
        ctx.ChangeTracker.AutoDetectChangesEnabled = false;

        var idThumbToFile = new Dictionary<int, long>(capacity: 200_000);

        // ---- 1. Volumes ----
        task.Detail = "Importando volumes…";
        var volMap = new Dictionary<int, CatalogVolume>();
        foreach (object[] r in db.StreamRows("Volume"))
        {
            var idVol = Convert.ToInt32(r[0]);
            var label = Str(r[6]);
            var netname = Str(r[7]);
            var alias = Str(r[8]);
            var serial = r[2] is null or DBNull ? null : Convert.ToInt64(r[2]).ToString();
            var root = !string.IsNullOrEmpty(netname) ? netname
                : !string.IsNullOrEmpty(alias) ? alias : label;
            var vol = new CatalogVolume
            {
                Kind = root.StartsWith(@"\\") ? VolumeKind.Network : VolumeKind.Local,
                Label = string.IsNullOrEmpty(label) ? root : label,
                SerialOrEndpoint = serial ?? root,
                RootPath = root.TrimEnd('\\', '/'),
                IsOnline = false
            };
            ctx.Volumes.Add(vol);
            volMap[idVol] = vol;
        }
        await ctx.SaveChangesAsync(ct);

        // ---- 2. Pastas (Path.name é relativo à raiz do volume, com '\') ----
        task.Detail = "Importando pastas…";
        var pathMap = new Dictionary<int, CatalogFolder>();
        // case-insensitive: o índice único do banco também é (collation CI)
        var byRel = new Dictionary<(long vol, string rel), CatalogFolder>(
            new RelFolderComparer());
        foreach (var v in volMap.Values)
        {
            var root = new CatalogFolder
            { VolumeId = v.Id, Name = v.Label, RelativePath = "" };
            ctx.Folders.Add(root);
            byRel[(v.Id, "")] = root;
        }
        foreach (object[] r in db.StreamRows("Path"))
        {
            var idPath = Convert.ToInt32(r[0]);
            var idVol = Convert.ToInt32(r[1]);
            var name = Str(r[3]).TrimEnd('\\', '/');
            if (!volMap.TryGetValue(idVol, out var vol) || name.Length == 0) continue;

            var rel = name.Replace('\\', '/');
            if (byRel.TryGetValue((vol.Id, rel), out var existing))
            {
                // path duplicado (só difere por case) — mapeia para a pasta existente
                pathMap[idPath] = existing;
                continue;
            }
            var parentRel = rel.Contains('/') ? rel[..rel.LastIndexOf('/')] : "";
            if (!byRel.TryGetValue((vol.Id, parentRel), out var parent))
                parent = EnsureStub(ctx, vol, parentRel, byRel);
            var folder = new CatalogFolder
            {
                VolumeId = vol.Id,
                Parent = parent,
                Name = rel.Contains('/') ? rel[(rel.LastIndexOf('/') + 1)..] : rel,
                RelativePath = rel
            };
            ctx.Folders.Add(folder);
            byRel[(vol.Id, rel)] = folder;
            pathMap[idPath] = folder;
        }
        await ctx.SaveChangesAsync(ct);

        // ---- 3. Arquivos + thumbnails (stream, 178k+) ----
        var fileCount = db.GetRealRowCount("Thumbnail");
        task.TotalItems = (int)Math.Min(fileCount, int.MaxValue);
        task.DoneItems = 0;
        var batch = new List<FileItem>(BatchSize);
        var headers = db.GetColumnNames("Thumbnail").ToList();
        var col = headers.Select((h, i) => (h, i)).ToDictionary(x => x.h, x => x.i);

        foreach (object[] r in db.StreamRows("Thumbnail"))
        {
            ct.ThrowIfCancellationRequested();
            var idThumb = Convert.ToInt32(r[col["idThumb"]]);
            var idPath = Convert.ToInt32(r[col["idPath"]]);
            if (!pathMap.TryGetValue(idPath, out var folder)) continue;
            var name = Str(r[col["name"]]);
            if (name.Length == 0) continue;

            var file = new FileItem
            {
                FolderId = folder.Id,
                Name = name,
                Extension = Path.GetExtension(name).TrimStart('.').ToLowerInvariant(),
                Kind = FileKindClassifier.Classify(name),
                Size = r[col["filelength"]] is null or DBNull ? 0
                    : (long)Convert.ToDecimal(r[col["filelength"]]),
                ModifiedUtc = ParseIso(Str(r[col["file_time_iso"]])),
                CreatedUtc = ParseIso(Str(r[col["file_time_iso"]])),
                Rating = r[col["rating"]] is null or DBNull ? (byte)0
                    : (byte)Math.Clamp(Convert.ToInt32(r[col["rating"]]), 0, 5),
                Width = r[col["width"]] is null or DBNull ? null : Convert.ToInt32(r[col["width"]]),
                Height = r[col["height"]] is null or DBNull ? null : Convert.ToInt32(r[col["height"]]),
                ContentHash = HexMd5(Str(r[col["md5"]])),
            };

            var thumbStr = Str(r[col["thumbnail"]]);
            var data = DecodeDataUri(thumbStr);
            if (data is { Length: > 0 })
            {
                var t = new Thumbnail
                {
                    Data = data,
                    MimeType = thumbStr.StartsWith("data:")
                        ? thumbStr[5..thumbStr.IndexOf(';')] : "image/jpeg",
                    Width = r[col["thumbnail_width"]] is null or DBNull ? 0
                        : Convert.ToInt32(r[col["thumbnail_width"]]),
                    Height = r[col["thumbnail_height"]] is null or DBNull ? 0
                        : Convert.ToInt32(r[col["thumbnail_height"]]),
                };
                // pHash + cor média para busca por similaridade/cor imediata
                try
                {
                    using var bmp = SkiaSharp.SKBitmap.Decode(data);
                    if (bmp is not null)
                    {
                        t.PHash = ThumbnailService.ComputeAHash(bmp);
                        t.AvgColor = ThumbnailService.ComputeAvgColor(bmp);
                    }
                }
                catch { /* thumb corrompido — importa sem hash */ }
                file.Thumbnail = t;
            }

            var meta = new Dictionary<string, string>();
            if (Str(r[col["taken_time_iso"]]) is { Length: > 0 } taken)
                meta["Taken"] = taken;
            if (Str(r[col["xmp"]]) is { Length: > 0 } xmp)
                meta["XMP"] = xmp;
            if (meta.Count > 0)
                file.MetadataJson = System.Text.Json.JsonSerializer.Serialize(meta);

            var annotation = Str(r[col["annotation"]]);
            if (annotation.Length > 0)
                file.Annotation = new Annotation { Text = annotation };

            batch.Add(file);
            idThumbToFile[idThumb] = 0; // preenchido após SaveChanges
            if (batch.Count >= BatchSize)
                await FlushFilesAsync(ctx, batch, idThumbToFile, ct);
            task.DoneItems++;
            task.Detail = $"Arquivos: {task.DoneItems:N0}/{fileCount:N0}";
        }
        await FlushFilesAsync(ctx, batch, idThumbToFile, ct);

        // ---- 4. Keywords + vínculos ----
        task.Detail = "Importando keywords…";
        var kwMap = new Dictionary<int, Keyword>();
        foreach (object[] r in db.StreamRows("Keyword"))
        {
            var kw = new Keyword { Name = Str(r[1]) };
            ctx.Keywords.Add(kw);
            kwMap[Convert.ToInt32(r[0])] = kw;
        }
        await ctx.SaveChangesAsync(ct);

        var links = new List<FileKeyword>(BatchSize);
        foreach (object[] r in db.StreamRows("ThumbnailKeyword"))
        {
            ct.ThrowIfCancellationRequested();
            var idThumb = Convert.ToInt32(r[0]);
            var idKw = Convert.ToInt32(r[1]);
            if (idThumbToFile.TryGetValue(idThumb, out var fid) && fid > 0 &&
                kwMap.TryGetValue(idKw, out var kw))
                links.Add(new FileKeyword { FileItemId = fid, KeywordId = kw.Id });
            if (links.Count >= BatchSize)
            { ctx.FileKeywords.AddRange(links); await ctx.SaveChangesAsync(ct); links.Clear(); }
        }
        ctx.FileKeywords.AddRange(links);
        await ctx.SaveChangesAsync(ct);

        // ---- 5. Galerias ----
        task.Detail = "Importando galerias…";
        var galMap = new Dictionary<int, Gallery>();
        foreach (object[] r in RowsIfAny(db, "Gallery"))
        {
            var g = new Gallery { Name = Str(r[1]) };
            ctx.Galleries.Add(g);
            galMap[Convert.ToInt32(r[0])] = g;
        }
        await ctx.SaveChangesAsync(ct);
        foreach (object[] r in RowsIfAny(db, "ThumbnailGallery"))
        {
            var idGal = Convert.ToInt32(r[0]);
            var idThumb = Convert.ToInt32(r[1]);
            var seq = r[2] is null or DBNull ? 0 : Convert.ToInt32(r[2]);
            if (galMap.TryGetValue(idGal, out var g) &&
                idThumbToFile.TryGetValue(idThumb, out var fid) && fid > 0)
                ctx.GalleryItems.Add(new GalleryItem
                { GalleryId = g.Id, FileItemId = fid, SortOrder = seq });
        }
        await ctx.SaveChangesAsync(ct);

        // ---- 6. Campos de usuário ----
        task.Detail = "Importando campos de usuário…";
        var ufDefs = RowsIfAny(db, "UserFieldsInfo")
            .OrderBy(r => r[5] is null or DBNull ? 0 : Convert.ToInt32(r[5]))
            .ToList();
        var ufCols = ufDefs.Select(r => Str(r[2])).ToList();   // uf_xxx
        var ufMap = new Dictionary<string, UserField>();
        foreach (var r in ufDefs)
        {
            var uf = new UserField
            { Name = Str(r[1]), DataType = $"jet-type-{Str(r[3])}" };
            ctx.UserFields.Add(uf);
            ufMap[Str(r[2])] = uf;
        }
        await ctx.SaveChangesAsync(ct);
        if (ufCols.Count > 0)
        {
            var ufHeaders = db.GetColumnNames("UserFields").ToList();
            var ufVals = new List<FileFieldValue>(BatchSize);
            foreach (object[] r in RowsIfAny(db, "UserFields"))
            {
                ct.ThrowIfCancellationRequested();
                var idThumbUdf = Convert.ToInt32(r[0]);
                if (!idThumbToFile.TryGetValue(idThumbUdf, out var fid) || fid <= 0)
                    continue;
                for (var i = 1; i < ufHeaders.Count && i < r.Length; i++)
                {
                    var cn = ufHeaders[i];
                    if (!ufMap.TryGetValue(cn, out var uf) || r[i] is null or DBNull)
                        continue;
                    var val = r[i].ToString();
                    if (val?.Length > 0)
                        ufVals.Add(new FileFieldValue
                        { UserFieldId = uf.Id, FileItemId = fid, Value = val });
                }
                if (ufVals.Count >= BatchSize)
                { ctx.FileFieldValues.AddRange(ufVals); await ctx.SaveChangesAsync(ct); ufVals.Clear(); }
            }
            ctx.FileFieldValues.AddRange(ufVals);
            await ctx.SaveChangesAsync(ct);
        }

        // ---- 7. Buscas salvas (found lists → SavedSearch com SQL legado) ----
        foreach (object[] r in RowsIfAny(db, "FoundLists"))
        {
            ctx.SavedSearches.Add(new SavedSearch
            {
                Name = Str(r[1]),
                CriteriaJson = System.Text.Json.JsonSerializer.Serialize(
                    new Dictionary<string, string> { ["legacySql"] = Str(r[3]) })
            });
        }
        await ctx.SaveChangesAsync(ct);

        task.Detail = $"Importação concluída: {fileCount:N0} arquivos, " +
                      $"{pathMap.Count:N0} pastas, {volMap.Count} volumes";
    }

    private async Task FlushFilesAsync(CatalogContext ctx, List<FileItem> batch,
        Dictionary<int, long> idThumbToFile, CancellationToken ct)
    {
        if (batch.Count == 0) return;
        ctx.Files.AddRange(batch);
        await ctx.SaveChangesAsync(ct);
        // mapa idThumb → FileItem.Id (a lista está na mesma ordem das chaves pendentes)
        var pending = idThumbToFile.Where(kv => kv.Value == 0)
            .Select(kv => kv.Key).ToList();
        for (var i = 0; i < pending.Count && i < batch.Count; i++)
            idThumbToFile[pending[i]] = batch[i].Id;
        batch.Clear();
        ctx.ChangeTracker.Clear(); // libera tracking — 178k+ entidades
    }

    private static CatalogFolder EnsureStub(CatalogContext ctx, CatalogVolume vol, string rel,
        Dictionary<(long vol, string rel), CatalogFolder> byRel)
    {
        if (rel.Length == 0) return byRel[(vol.Id, "")];
        if (byRel.TryGetValue((vol.Id, rel), out var f)) return f;
        var parent = rel.Contains('/')
            ? EnsureStub(ctx, vol, rel[..rel.LastIndexOf('/')], byRel)
            : byRel[(vol.Id, "")];
        var folder = new CatalogFolder
        {
            VolumeId = vol.Id,
            Parent = parent,
            Name = rel[(rel.LastIndexOf('/') + 1)..],
            RelativePath = rel
        };
        ctx.Folders.Add(folder);
        byRel[(vol.Id, rel)] = folder;
        return folder;
    }

    /// <summary>StreamRows só se a tabela tiver linhas — tabelas vazias disparam
    /// varredura completa do arquivo no leitor (minutos em catálogos grandes).</summary>
    private static IEnumerable<object[]> RowsIfAny(AccessReader db, string table)
        => db.GetRealRowCount(table) > 0
            ? db.StreamRows(table)
            : Enumerable.Empty<object[]>();

    /// <summary>Comparador case-insensitive para chaves (volumeId, caminho relativo).</summary>
    private sealed class RelFolderComparer : IEqualityComparer<(long vol, string rel)>
    {
        public bool Equals((long vol, string rel) x, (long vol, string rel) y)
            => x.vol == y.vol && string.Equals(x.rel, y.rel, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((long vol, string rel) k)
            => HashCode.Combine(k.vol, k.rel.ToUpperInvariant());
    }

    private static string Str(object? v) => v is null or DBNull ? "" : v.ToString() ?? "";

    private static DateTime ParseIso(string s)
        => DateTime.TryParse(s, out var d) ? d : DateTime.UnixEpoch;

    /// <summary>Decodifica "data:image/...;base64,...." → bytes.</summary>
    private static byte[]? DecodeDataUri(string s)
    {
        if (s.Length == 0) return null;
        var comma = s.IndexOf(',');
        if (comma < 0) return null;
        try { return Convert.FromBase64String(s[(comma + 1)..]); }
        catch { return null; }
    }

    /// <summary>"15-99-27-..." (hex com traços) → hex puro.</summary>
    private static string? HexMd5(string s)
    {
        var clean = s.Replace("-", "");
        return clean.Length >= 8 ? clean.ToLowerInvariant() : null;
    }
}
