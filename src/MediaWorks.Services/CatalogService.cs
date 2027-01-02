using System.Text.Json;
using MediaWorks.Core.Entities;
using MediaWorks.Core.Storage;
using MediaWorks.Data;
using MediaWorks.Storage.Local;
using MediaWorks.Storage.Remote;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Services;

/// <summary>
/// Estado do catálogo aberto + operações de alto nível (criar/abrir catálogo,
/// registrar volumes). Persiste a última conexão em settings.json.
/// </summary>
public class CatalogService
{
    private static readonly string SettingsPath = Path.Combine(
        MediaWorks.Core.AppPaths.DataDir, "settings.json");

    public CatalogOptions? Options { get; private set; }

    public bool IsOpen => Options is not null;

    public IStorageProvider LocalStorage { get; } = new LocalStorageProvider();

    // Provider por volume (remotos conectados sob demanda; só sucessos ficam em cache)
    private readonly Dictionary<long, IStorageProvider> _storageCache = new();

    /// <summary>
    /// Provider de storage para um volume: Local devolve <see cref="LocalStorage"/>;
    /// FTP/SFTP conecta sob demanda com as credenciais de
    /// <see cref="CatalogVolume.CredentialRef"/> (DPAPI) e mantém cache.
    /// Falhas de conexão não são cacheadas — nova chamada tenta de novo.
    /// </summary>
    public async Task<IStorageProvider?> StorageForAsync(CatalogVolume volume)
    {
        if (volume.Kind == VolumeKind.Local) return LocalStorage;
        lock (_storageCache)
            if (_storageCache.TryGetValue(volume.Id, out var s)) return s;
        var provider = await ConnectRemoteAsync(volume);
        if (provider is not null)
            lock (_storageCache) _storageCache[volume.Id] = provider;
        return provider;
    }

    private static async Task<IStorageProvider?> ConnectRemoteAsync(CatalogVolume v)
    {
        var spec = RemoteCredentials.Unpack(v.CredentialRef);
        if (spec is null) return null;
        return v.Kind switch
        {
            VolumeKind.Ftp => await FtpStorageProvider.ConnectAsync(
                spec.Host, spec.Port, spec.User, spec.Password, spec.Ssl),
            VolumeKind.Sftp => await SftpStorageProvider.ConnectAsync(
                spec.Host, spec.Port, spec.User, spec.Password),
            _ => null
        };
    }

    /// <summary>Opção de provider exibida na UI de "Novo catálogo".</summary>
    public sealed record CatalogProviderOption(
        CatalogProvider Provider, string Label, string SampleConnection);

    /// <summary>Provedores de banco disponíveis na UI de "Novo catálogo".</summary>
    public static IReadOnlyList<CatalogProviderOption> AvailableProviders { get; } =
    [
        new(CatalogProvider.Sqlite, "SQLite — arquivo local (instância única)",
            "Data Source=MediaWorks.mwdb"), // relativo: resolve em DataDir (portátil: <exe>\Data)
        new(CatalogProvider.SqlServer, "SQL Server LocalDB (local)",
            @"Server=(localdb)\MSSQLLocalDB;Database=MediaWorks;Integrated Security=true"),
        new(CatalogProvider.SqlServer, "SQL Server",
            @"Server=meu-servidor;Database=MediaWorks;User Id=usuario;Password=senha;Encrypt=true"),
        new(CatalogProvider.PostgreSql, "PostgreSQL",
            @"Host=localhost;Database=mediaworks;Username=usuario;Password=senha"),
        new(CatalogProvider.MySql, "MySQL / MariaDB",
            @"Server=localhost;Database=mediaworks;Uid=usuario;Pwd=senha"),
        new(CatalogProvider.Oracle, "Oracle Database",
            @"User Id=usuario;Password=senha;Data Source=localhost:1521/XEPDB1"),
    ];

    private readonly DbContextOptions<CatalogContext>? _dbOptions;
    private readonly SqliteCatalogLock _sqliteLock = new();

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

    /// <summary>Cria FileOpsService compartilhando o seam de teste (se houver).</summary>
    public FileOpsService CreateFileOps()
        => new(Options!, _dbOptions);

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

    /// <summary>Entrada de "catálogos recentes" persistida em settings.json.</summary>
    public sealed record RecentCatalog(
        CatalogProvider Provider, string ConnectionString, string Label);

    private List<RecentCatalog> _recent = [];

    /// <summary>Catálogos abertos recentemente (mais recente primeiro, máx. 8).</summary>
    public IReadOnlyList<RecentCatalog> RecentCatalogs
    {
        get
        {
            if (_recent.Count == 0) _recent = LoadRecent();
            return _recent;
        }
    }

    private void SaveLastCatalog()
    {
        _ = RecentCatalogs; // garante lista carregada — senão serializa vazia
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        var json = JsonSerializer.Serialize(new
        {
            catalog = Options is null ? null : new
            {
                provider = (int)Options.Provider,
                connectionString = Options.ConnectionString
            },
            recent = _recent.Select(r => new
            {
                provider = (int)r.Provider,
                connectionString = r.ConnectionString,
                label = r.Label
            }).ToList()
        });
        File.WriteAllText(SettingsPath, json);
    }

    private static List<RecentCatalog> LoadRecent()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return [];
            var json = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(SettingsPath));
            if (!json.TryGetProperty("recent", out var arr)) return [];
            return arr.EnumerateArray().Select(e => new RecentCatalog(
                (CatalogProvider)e.GetProperty("provider").GetInt32(),
                e.GetProperty("connectionString").GetString()!,
                e.GetProperty("label").GetString()!)).ToList();
        }
        catch { return []; }
    }

    private void TouchRecent(CatalogOptions options)
    {
        _ = RecentCatalogs; // garante carga da lista persistida
        MergeRecent(_recent, options);
    }

    /// <summary>
    /// Insere/sobe a conexão ao topo dos conhecidos (máx. 32). Preserva nome
    /// personalizado quando o usuário renomeou na tela de catálogos.
    /// </summary>
    internal static void MergeRecent(List<RecentCatalog> recent, CatalogOptions options)
    {
        var label = recent.FirstOrDefault(r =>
            r.ConnectionString == options.ConnectionString
            && r.Provider == options.Provider)?.Label
            ?? DescribeConnection(options);
        recent.RemoveAll(r => r.ConnectionString == options.ConnectionString
            && r.Provider == options.Provider);
        recent.Insert(0, new RecentCatalog(
            options.Provider, options.ConnectionString, label));
        if (recent.Count > 32) recent.RemoveRange(32, recent.Count - 32);
    }

    /// <summary>Remove um catálogo da lista de conhecidos (não apaga o banco).</summary>
    public void RemoveRecent(RecentCatalog entry)
    {
        _ = RecentCatalogs;
        RemoveFromList(_recent, entry);
        SaveLastCatalog();
    }

    internal static void RemoveFromList(List<RecentCatalog> recent, RecentCatalog entry)
        => recent.RemoveAll(r => r.ConnectionString == entry.ConnectionString
            && r.Provider == entry.Provider);

    /// <summary>Renomeia a entrada na lista de conhecidos.</summary>
    public void RenameRecent(RecentCatalog entry, string label)
    {
        _ = RecentCatalogs;
        var i = _recent.FindIndex(r =>
            r.ConnectionString == entry.ConnectionString
            && r.Provider == entry.Provider);
        if (i < 0) return;
        _recent[i] = entry with { Label = label };
        SaveLastCatalog();
    }

    /// <summary>Rótulo curto da conexão: "LocalDB — MediaWorks" etc.</summary>
    private static string DescribeConnection(CatalogOptions o)
    {
        var cs = o.ConnectionString;
        string? db = null, server = null;
        foreach (var part in cs.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            var k = kv[0].Trim();
            if (k.Equals("Database", StringComparison.OrdinalIgnoreCase)
                || k.Equals("Initial Catalog", StringComparison.OrdinalIgnoreCase))
                db = kv[1].Trim();
            if (k.Equals("Server", StringComparison.OrdinalIgnoreCase)
                || k.Equals("Host", StringComparison.OrdinalIgnoreCase)
                || k.Equals("Data Source", StringComparison.OrdinalIgnoreCase))
                server = kv[1].Trim();
        }
        var prov = o.Provider.ToString();
        return db is not null && server is not null ? $"{prov}: {db} @ {server}"
            : db is not null ? $"{prov}: {db}"
            : $"{prov}: {(cs.Length > 48 ? cs[..48] + "…" : cs)}";
    }

    /// <summary>Abre um catálogo existente.</summary>
    public async Task<bool> OpenAsync(CatalogOptions options, CancellationToken ct = default)
    {
        AcquireSqliteLock(options);
        try
        {
            // SQLite: CanConnect criaria um arquivo vazio — exigir arquivo existente
            var dbFile = SqliteCatalogLock.AppliesTo(options)
                ? SqliteCatalogLock.DatabaseFile(options.ConnectionString) : null;
            if (dbFile is not null && !File.Exists(dbFile))
            {
                _sqliteLock.Release();
                return false;
            }
            if (!await CatalogContextFactory.CanConnectAsync(options, ct))
            {
                _sqliteLock.Release();
                return false;
            }
            await CatalogContextFactory.EnsureCreatedAsync(options, ct);
        }
        catch
        {
            _sqliteLock.Release();
            throw;
        }
        Options = options;
        TouchRecent(options);
        SaveLastCatalog();
        return true;
    }

    /// <summary>Cria um catálogo novo (schema) e o abre.</summary>
    public async Task CreateAsync(CatalogOptions options, CancellationToken ct = default)
    {
        AcquireSqliteLock(options);
        try
        {
            await CatalogContextFactory.EnsureCreatedAsync(options, ct);
        }
        catch
        {
            _sqliteLock.Release();
            throw;
        }
        Options = options;
        TouchRecent(options);
        SaveLastCatalog();
    }

    /// <summary>
    /// Catálogo SQLite é single-instance: adquire lockfile exclusivo ou lança
    /// <see cref="InvalidOperationException"/> (outra instância já o detém).
    /// </summary>
    private void AcquireSqliteLock(CatalogOptions options)
    {
        if (!SqliteCatalogLock.AppliesTo(options)) return;
        var dbFile = SqliteCatalogLock.DatabaseFile(options.ConnectionString);
        if (dbFile is null) return;
        if (!_sqliteLock.TryAcquire(dbFile))
            throw new InvalidOperationException(
                $"O catálogo \"{Path.GetFileName(dbFile)}\" já está aberto em outra instância " +
                "do MediaWorks. Catálogos SQLite aceitam apenas uma instância por vez — " +
                "feche a outra instância ou use um catálogo client/server.");
    }

    public void Close()
    {
        // pool do Microsoft.Data.Sqlite segura o handle do .mwdb — limpar ao fechar
        if (Options?.Provider == CatalogProvider.Sqlite)
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _sqliteLock.Release();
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

    public async Task SetColorLabelAsync(IEnumerable<long> fileIds, string? label,
        CancellationToken ct = default)
    {
        if (Options is null) return;
        await using var ctx = CreateContext();
        var files = await ctx.Files.Where(f => fileIds.Contains(f.Id)).ToListAsync(ct);
        foreach (var f in files) f.ColorLabel = label;
        await ctx.SaveChangesAsync(ct);
    }

    public async Task SetFlagAsync(IEnumerable<long> fileIds, sbyte flag,
        CancellationToken ct = default)
    {
        if (Options is null) return;
        await using var ctx = CreateContext();
        var files = await ctx.Files.Where(f => fileIds.Contains(f.Id)).ToListAsync(ct);
        foreach (var f in files) f.Flag = flag;
        await ctx.SaveChangesAsync(ct);
    }

    /// <summary>Anos com arquivos catalogados (nó "Timeline").</summary>
    public async Task<List<(int Year, int Count)>> GetTimelineYearsAsync(
        CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.Files
            .GroupBy(f => f.CreatedUtc.Year)
            .Select(g => new ValueTuple<int, int>(g.Key, g.Count()))
            .ToListAsync(ct);
    }

    /// <summary>Arquivos criados em um ano (aba da Timeline).</summary>
    public async Task<List<FileItem>> GetFilesByYearAsync(int year,
        CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return Enabled(await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.Thumbnail)
            .Where(f => f.CreatedUtc.Year == year)
            .OrderBy(f => f.CreatedUtc)
            .Take(2000)
            .ToListAsync(ct));
    }

    /// <summary>Arquivos com rating ≥ mínimo (nó "Favoritas").</summary>
    public async Task<List<FileItem>> GetFavoritesAsync(byte minRating = 4,
        CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return Enabled(await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.Thumbnail)
            .Where(f => f.Rating >= minRating)
            .OrderByDescending(f => f.Rating).ThenBy(f => f.Name)
            .ToListAsync(ct));
    }

    /// <summary>
    /// Agrupa arquivos por perceptual hash similar (distância de Hamming ≤ <paramref name="maxDistance"/>)
    /// e retorna os que têm duplicatas.
    /// </summary>
    public async Task<List<FileItem>> FindDuplicatesAsync(int maxDistance = 8,
        CancellationToken ct = default, Core.Tasks.TaskItem? task = null)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        // fase 1: só ids+hashes (nunca carrega blobs — catálogos grandes explodiriam RAM)
        // PHash == all-1 = thumbnail uniforme (sólido) → casaria com tudo
        var rows = await ctx.Thumbnails
            .Where(t => t.PHash != null && t.PHash != ulong.MaxValue)
            .Select(t => new { t.FileItemId, PHash = t.PHash!.Value })
            .ToListAsync(ct);

        // arrays planos: inner loop sem dereference de objeto (~3-5x mais rápido)
        var n = rows.Count;
        var hashes = new ulong[n];
        var idsArr = new long[n];
        for (var i = 0; i < n; i++) { hashes[i] = rows[i].PHash; idsArr[i] = rows[i].FileItemId; }

        // union-find lock-free: checagem O(n²) paralela, grupos = componentes
        // conectados (determinístico — o agrupamento greedy não paraleliza)
        var parent = new int[n];
        for (var i = 0; i < n; i++) parent[i] = i;

        int Find(int x)
        {
            while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
            return x;
        }
        void Union(int a, int b)
        {
            while (true)
            {
                var ra = Find(a); var rb = Find(b);
                if (ra == rb) return;
                var lo = Math.Min(ra, rb); var hi = Math.Max(ra, rb);
                if (System.Threading.Interlocked.CompareExchange(
                        ref parent[hi], lo, hi) == hi) return;
            }
        }

        var progress = task is null ? null : new ProgressReporter(n, task);
        System.Threading.Tasks.Parallel.For(0, n, i =>
        {
            var hi = hashes[i];
            for (var j = i + 1; j < n; j++)
                if (Hamming(hi, hashes[j]) <= maxDistance)
                    Union(i, j);
            progress?.Tick();
        });

        var groups = new Dictionary<int, List<long>>();
        for (var i = 0; i < n; i++)
        {
            var r = Find(i);
            if (!groups.TryGetValue(r, out var g)) groups[r] = g = [];
            g.Add(idsArr[i]);
        }

        // fase 2: carrega só os FileItems casados (em blocos — limite de parâmetros)
        var ids = groups.Values.Where(g => g.Count > 1).SelectMany(g => g).ToHashSet();
        var result = new List<FileItem>();
        foreach (var chunk in ids.Chunk(900))
            result.AddRange(await ctx.Files
                .Where(f => chunk.Contains(f.Id))
                .Include(f => f.Folder).ThenInclude(f => f.Volume)
                .Include(f => f.Thumbnail)
                .ToListAsync(ct));
        return result;

        static int Hamming(ulong a, ulong b)
            => System.Numerics.BitOperations.PopCount(a ^ b);
    }

    /// <summary>Progresso leve do O(n²) de duplicatas (1 tick por linha externa).</summary>
    private sealed class ProgressReporter
    {
        private readonly int _total;
        private readonly Core.Tasks.TaskItem _task;
        private int _done;
        public ProgressReporter(int total, Core.Tasks.TaskItem task)
        { _total = total; _task = task; }
        public void Tick()
        {
            var d = System.Threading.Interlocked.Increment(ref _done);
            if (d % 512 == 0) _task.Detail = $"comparando {d:N0}/{_total:N0}";
        }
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

    // ---------- Búsquedas guardadas ----------

    public async Task<List<SavedSearch>> GetSavedSearchesAsync(CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.SavedSearches.OrderBy(s => s.Name).ToListAsync(ct);
    }

    public async Task<SavedSearch?> SaveSearchAsync(string name, string criteriaJson,
        CancellationToken ct = default)
    {
        if (Options is null || string.IsNullOrWhiteSpace(name)) return null;
        await using var ctx = CreateContext();
        var s = await ctx.SavedSearches.FirstOrDefaultAsync(x => x.Name == name.Trim(), ct);
        if (s is null)
        {
            s = new SavedSearch { Name = name.Trim(), CriteriaJson = criteriaJson };
            ctx.SavedSearches.Add(s);
        }
        else s.CriteriaJson = criteriaJson;
        await ctx.SaveChangesAsync(ct);
        return s;
    }

    public async Task DeleteSavedSearchAsync(long id, CancellationToken ct = default)
    {
        if (Options is null) return;
        await using var ctx = CreateContext();
        var s = await ctx.SavedSearches.FindAsync(new object[] { id }, ct);
        if (s is not null) { ctx.SavedSearches.Remove(s); await ctx.SaveChangesAsync(ct); }
    }

    // ---------- Campos definidos por el usuario ----------

    public async Task<List<UserField>> GetUserFieldsAsync(CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.UserFields.OrderBy(f => f.Name).ToListAsync(ct);
    }

    public async Task<UserField?> CreateUserFieldAsync(string name, string? dataType = null,
        CancellationToken ct = default)
    {
        if (Options is null || string.IsNullOrWhiteSpace(name)) return null;
        await using var ctx = CreateContext();
        var f = new UserField { Name = name.Trim(), DataType = dataType };
        ctx.UserFields.Add(f);
        await ctx.SaveChangesAsync(ct);
        return f;
    }

    /// <summary>Asigna el valor de un campo a un archivo (upsert).</summary>
    public async Task SetFieldValueAsync(long fileId, long fieldId, string? value,
        CancellationToken ct = default)
    {
        if (Options is null) return;
        await using var ctx = CreateContext();
        var v = await ctx.FileFieldValues
            .FirstOrDefaultAsync(x => x.FileItemId == fileId && x.UserFieldId == fieldId, ct);
        if (v is null)
        {
            v = new FileFieldValue { FileItemId = fileId, UserFieldId = fieldId, Value = value };
            ctx.FileFieldValues.Add(v);
        }
        else v.Value = value;
        await ctx.SaveChangesAsync(ct);
    }

    /// <summary>Campos+valores de un archivo (para el panel de detalles).</summary>
    public async Task<List<(string Field, string? Value)>> GetFileFieldValuesAsync(long fileId,
        CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.FileFieldValues
            .Where(v => v.FileItemId == fileId)
            .Join(ctx.UserFields, v => v.UserFieldId, f => f.Id, (v, f) =>
                new ValueTuple<string, string?>(f.Name, v.Value))
            .ToListAsync(ct);
    }

    // ---------- Galerias ----------

    public async Task<List<Gallery>> GetGalleriesAsync(CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.Galleries
            .Select(g => new Gallery { Id = g.Id, Name = g.Name, RuleJson = g.RuleJson })
            .OrderBy(g => g.Name).ToListAsync(ct);
    }

    public async Task<Gallery?> CreateGalleryAsync(string name, CancellationToken ct = default)
    {
        if (Options is null || string.IsNullOrWhiteSpace(name)) return null;
        await using var ctx = CreateContext();
        var g = new Gallery { Name = name.Trim() };
        ctx.Galleries.Add(g);
        await ctx.SaveChangesAsync(ct);
        return g;
    }

    /// <summary>Cria uma galeria inteligente (membros calculados pela regra).</summary>
    public async Task<Gallery?> CreateSmartGalleryAsync(string name,
        SmartGalleryRule rule, string? description = null, CancellationToken ct = default)
    {
        if (Options is null || string.IsNullOrWhiteSpace(name)) return null;
        await using var ctx = CreateContext();
        var g = new Gallery
        {
            Name = name.Trim(),
            Description = description,
            RuleJson = System.Text.Json.JsonSerializer.Serialize(rule)
        };
        ctx.Galleries.Add(g);
        await ctx.SaveChangesAsync(ct);
        return g;
    }

    /// <summary>Aplica a regra de galeria inteligente sobre os arquivos.</summary>
    private static IQueryable<FileItem> ApplySmartRule(
        IQueryable<FileItem> q, SmartGalleryRule r)
    {
        if (r.Kind.HasValue) q = q.Where(f => f.Kind == r.Kind.Value);
        if (r.MinRating.HasValue) q = q.Where(f => f.Rating >= r.MinRating.Value);
        if (!string.IsNullOrWhiteSpace(r.ColorLabel))
            q = q.Where(f => f.ColorLabel == r.ColorLabel);
        if (!string.IsNullOrWhiteSpace(r.NameLike))
            q = q.Where(f => f.Name.Contains(r.NameLike!));
        if (!string.IsNullOrWhiteSpace(r.Keyword))
            q = q.Where(f => f.FileKeywords.Any(fk => fk.Keyword.Name == r.Keyword));
        return q;
    }

    /// <summary>Adiciona arquivos à galeria (ignora duplicatas; no-op em inteligentes).</summary>
    public async Task AddToGalleryAsync(long galleryId, IEnumerable<long> fileIds,
        CancellationToken ct = default)
    {
        if (Options is null) return;
        var ids = fileIds.ToList();
        if (ids.Count == 0) return;
        await using var ctx = CreateContext();
        if (await ctx.Galleries.AnyAsync(g => g.Id == galleryId && g.RuleJson != null, ct))
            return;
        var existing = await ctx.GalleryItems
            .Where(gi => gi.GalleryId == galleryId && ids.Contains(gi.FileItemId))
            .Select(gi => gi.FileItemId).ToListAsync(ct);
        var next = await ctx.GalleryItems
            .Where(gi => gi.GalleryId == galleryId)
            .Select(gi => (int?)gi.SortOrder).MaxAsync(ct) ?? -1;
        foreach (var id in ids.Where(i => !existing.Contains(i)))
            ctx.GalleryItems.Add(new GalleryItem
            { GalleryId = galleryId, FileItemId = id, SortOrder = ++next });
        await ctx.SaveChangesAsync(ct);
    }

    public async Task<List<FileItem>> GetGalleryFilesAsync(long galleryId,
        CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        var gallery = await ctx.Galleries.FindAsync([galleryId], ct);
        if (gallery?.RuleJson is { Length: > 0 } json)
        {
            var rule = System.Text.Json.JsonSerializer.Deserialize<SmartGalleryRule>(json);
            if (rule is not null)
                return Enabled(await ApplySmartRule(ctx.Files
                        .Include(f => f.Folder).ThenInclude(f => f.Volume)
                        .Include(f => f.Thumbnail)
                        .Include(f => f.FileKeywords).ThenInclude(fk => fk.Keyword), rule)
                    .OrderBy(f => f.Name).ToListAsync(ct));
        }
        var items = await ctx.GalleryItems
            .Where(gi => gi.GalleryId == galleryId)
            .Include(gi => gi.FileItem).ThenInclude(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(gi => gi.FileItem.Thumbnail)
            .OrderBy(gi => gi.SortOrder)
            .ToListAsync(ct);
        return items.Select(gi => gi.FileItem).ToList();
    }

    /// <summary>Remove arquivos de uma galeria (não apaga os arquivos).</summary>
    public async Task RemoveFromGalleryAsync(long galleryId, IEnumerable<long> fileIds,
        CancellationToken ct = default)
    {
        if (Options is null) return;
        var ids = fileIds.ToList();
        await using var ctx = CreateContext();
        var items = await ctx.GalleryItems
            .Where(gi => gi.GalleryId == galleryId && ids.Contains(gi.FileItemId))
            .ToListAsync(ct);
        if (items.Count == 0) return;
        ctx.GalleryItems.RemoveRange(items);
        await ctx.SaveChangesAsync(ct);
    }

    /// <summary>Apaga uma galeria (mantém os arquivos catalogados).</summary>
    /// <summary>
    /// Remove uma pasta (e toda a subárvore) do catálogo — não toca no disco.
    /// A FK self-reference é Restrict, então removemos da mais profunda para a raiz.
    /// </summary>
    public async Task DeleteFolderAsync(long folderId, CancellationToken ct = default)
    {
        if (Options is null) return;
        await using var ctx = CreateContext();
        var folder = await ctx.Folders.FindAsync([folderId], ct);
        if (folder is null) return;
        var prefix = folder.RelativePath.Length == 0 ? "" : folder.RelativePath + "/";
        var all = await ctx.Folders
            .Where(f => f.VolumeId == folder.VolumeId)
            .ToListAsync(ct);
        var doomed = all.Where(f =>
            f.RelativePath == folder.RelativePath ||
            (prefix.Length > 0 && f.RelativePath.StartsWith(prefix)) ||
            (prefix.Length == 0))
            .OrderByDescending(f => f.RelativePath.Length) // mais profundas primeiro
            .ToList();
        var folderIds = doomed.Select(f => f.Id).ToList();
        ctx.Files.RemoveRange(await ctx.Files
            .Where(f => folderIds.Contains(f.FolderId)).ToListAsync(ct));
        ctx.Folders.RemoveRange(doomed);
        await ctx.SaveChangesAsync(ct);
    }

    /// <summary>Remove um volume inteiro do catálogo (pastas, arquivos, thumbs).</summary>
    public async Task DeleteVolumeAsync(long volumeId, CancellationToken ct = default)
    {
        if (Options is null) return;
        await using var ctx = CreateContext();
        var vol = await ctx.Volumes.FindAsync([volumeId], ct);
        if (vol is null) return;
        var folders = await ctx.Folders
            .Where(f => f.VolumeId == volumeId)
            .OrderByDescending(f => f.RelativePath.Length)
            .ToListAsync(ct);
        var folderIds = folders.Select(f => f.Id).ToList();
        ctx.Files.RemoveRange(await ctx.Files
            .Where(f => folderIds.Contains(f.FolderId)).ToListAsync(ct));
        ctx.Folders.RemoveRange(folders);
        ctx.Volumes.Remove(vol);
        await ctx.SaveChangesAsync(ct);
    }

    public async Task DeleteGalleryAsync(long galleryId, CancellationToken ct = default)
    {
        if (Options is null) return;
        await using var ctx = CreateContext();
        var items = await ctx.GalleryItems.Where(gi => gi.GalleryId == galleryId).ToListAsync(ct);
        ctx.GalleryItems.RemoveRange(items);
        var g = await ctx.Galleries.FindAsync([galleryId], ct);
        if (g is not null) ctx.Galleries.Remove(g);
        await ctx.SaveChangesAsync(ct);
    }

    /// <summary>Arquivos ordenados por similaridade visual (distância de pHash).</summary>
    public async Task<List<FileItem>> FindSimilarAsync(long fileId, int maxDistance = 24,
        int limit = 200, CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        var hash = await ctx.Thumbnails.Where(t => t.FileItemId == fileId)
            .Select(t => t.PHash).FirstOrDefaultAsync(ct);
        if (hash is not ulong h || h == ulong.MaxValue) return [];
        var pairs = await ctx.Thumbnails
            .Where(t => t.PHash != null && t.PHash != ulong.MaxValue
                && t.FileItemId != fileId)
            .Select(t => new { t.FileItemId, PHash = t.PHash!.Value })
            .ToListAsync(ct);
        var ranked = pairs
            .Select(p => (p.FileItemId, d: Hamming(h, p.PHash)))
            .Where(x => x.d <= maxDistance)
            .OrderBy(x => x.d).Take(limit).ToList();
        return await LoadFilesRankedAsync(ctx, ranked.Select(x => x.FileItemId),
            ranked.ToDictionary(x => x.FileItemId, x => x.d), ct);
    }

    /// <summary>Nº de arquivos por pasta (para contadores da árvore de navegação).</summary>
    public async Task<Dictionary<long, int>> GetFolderCountsAsync(CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return await ctx.Files
            .GroupBy(f => f.FolderId)
            .Select(g => new { g.Key, C = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.C, ct);
    }

    // ---------- Sessões multi-instância ----------

    /// <summary>Registra esta instância no catálogo; retorna o id da sessão.</summary>
    public async Task<string?> RegisterSessionAsync(string? appVersion,
        CancellationToken ct = default)
    {
        if (Options is null) return null;
        await using var ctx = CreateContext();
        var session = new CatalogSession
        {
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            AppVersion = appVersion,
        };
        ctx.CatalogSessions.Add(session);
        await ctx.SaveChangesAsync(ct);
        return session.Id;
    }

    /// <summary>Atualiza o heartbeat da sessão e remove sessões mortas (>10 min).</summary>
    public async Task<int> HeartbeatAsync(string sessionId, CancellationToken ct = default)
    {
        if (Options is null) return 0;
        await using var ctx = CreateContext();
        var now = DateTime.UtcNow;
        var stale = now.AddMinutes(-10);
        await ctx.CatalogSessions
            .Where(s => s.HeartbeatUtc < stale)
            .ExecuteDeleteAsync(ct);
        await ctx.CatalogSessions
            .Where(s => s.Id == sessionId)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.HeartbeatUtc, now), ct);
        return await ctx.CatalogSessions.CountAsync(s => s.HeartbeatUtc >= stale, ct);
    }

    /// <summary>Encerra a sessão (fechamento do app/catálogo).</summary>
    public async Task EndSessionAsync(string? sessionId, CancellationToken ct = default)
    {
        if (Options is null || sessionId is null) return;
        await using var ctx = CreateContext();
        await ctx.CatalogSessions.Where(s => s.Id == sessionId)
            .ExecuteDeleteAsync(ct);
    }

    /// <summary>Sessões ativas (heartbeat nos últimos 10 min).</summary>
    public async Task<List<CatalogSession>> GetActiveSessionsAsync(CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        var stale = DateTime.UtcNow.AddMinutes(-10);
        return await ctx.CatalogSessions
            .Where(s => s.HeartbeatUtc >= stale)
            .OrderBy(s => s.StartedUtc).ToListAsync(ct);
    }

    /// <summary>Arquivos com cor dominante próxima à do arquivo dado, ordenados.</summary>
    public async Task<List<FileItem>> FindSimilarByColorAsync(long fileId,
        int maxDistance = 80, int limit = 200, CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        var color = await ctx.Thumbnails.Where(t => t.FileItemId == fileId)
            .Select(t => t.AvgColor).FirstOrDefaultAsync(ct);
        if (color is not int c) return [];
        var pairs = await ctx.Thumbnails
            .Where(t => t.AvgColor != null && t.FileItemId != fileId)
            .Select(t => new { t.FileItemId, AvgColor = t.AvgColor!.Value })
            .ToListAsync(ct);
        var ranked = pairs
            .Select(p => (p.FileItemId, d: ColorDistance(c, p.AvgColor)))
            .Where(x => x.d <= maxDistance)
            .OrderBy(x => x.d).Take(limit).ToList();
        return await LoadFilesRankedAsync(ctx, ranked.Select(x => x.FileItemId),
            ranked.ToDictionary(x => x.FileItemId, x => x.d), ct);
    }

    /// <summary>Carrega FileItems (Folder/Volume/Thumbnail) por ids, na ordem do rank.</summary>
    private static async Task<List<FileItem>> LoadFilesRankedAsync(
        CatalogContext ctx, IEnumerable<long> ids, Dictionary<long, int> rank,
        CancellationToken ct)
    {
        var files = new List<FileItem>();
        foreach (var chunk in ids.ToHashSet().Chunk(900))
            files.AddRange(await ctx.Files
                .Where(f => chunk.Contains(f.Id))
                .Include(f => f.Folder).ThenInclude(f => f.Volume)
                .Include(f => f.Thumbnail)
                .ToListAsync(ct));
        return files.OrderBy(f => rank.GetValueOrDefault(f.Id)).ToList();
    }

    /// <summary>Busca semântica: arquivos cujo embedding de IA é mais próximo
    /// do vetor de consulta (imagem ou texto). Requer embeddings gerados.</summary>
    public async Task<List<(FileItem File, float Score)>> SemanticSearchAsync(
        float[] query, int top = 60, CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        var candidates = await ctx.Files
            .Where(f => f.EmbeddingJson != null)
            .Select(f => new { f.Id, f.EmbeddingJson })
            .ToListAsync(ct);
        var scored = new List<(long Id, float Score)>();
        foreach (var f in candidates)
        {
            float[]? emb = null;
            try { emb = System.Text.Json.JsonSerializer.Deserialize<float[]>(f.EmbeddingJson!); }
            catch { }
            if (emb is { Length: > 0 })
                scored.Add((f.Id, Services.Ai.VectorMath.Cosine(query, emb)));
        }
        var topIds = scored.OrderByDescending(x => x.Score).Take(top)
            .Select(x => x.Id).ToList();
        var files = new List<FileItem>();
        foreach (var chunk in topIds.Chunk(900))
            files.AddRange(await ctx.Files
                .Where(f => chunk.Contains(f.Id))
                .Include(f => f.Folder).ThenInclude(f => f.Volume)
                .Include(f => f.Thumbnail)
                .ToListAsync(ct));
        var byId = files.ToDictionary(f => f.Id);
        var scoreOf = scored.ToDictionary(x => x.Id, x => x.Score);
        return topIds.Where(byId.ContainsKey)
            .Select(id => (byId[id], scoreOf[id])).ToList();
    }

    /// <summary>Distância euclidiana RGB entre cores empacotadas em 0xRRGGBB.</summary>
    public static int ColorDistance(int a, int b)
    {
        var dr = ((a >> 16) & 0xFF) - ((b >> 16) & 0xFF);
        var dg = ((a >> 8) & 0xFF) - ((b >> 8) & 0xFF);
        var db = (a & 0xFF) - (b & 0xFF);
        return (int)Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    private static int Hamming(ulong a, ulong b)
        => System.Numerics.BitOperations.PopCount(a ^ b);

    /// <summary>Arquivos completos por ids (folder/volume, keywords, anotação).</summary>
    public async Task<List<FileItem>> GetFileEntitiesAsync(IEnumerable<long> ids,
        CancellationToken ct = default)
    {
        if (Options is null) return [];
        var list = ids.ToList();
        await using var ctx = CreateContext();
        return Enabled(await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.FileKeywords).ThenInclude(fk => fk.Keyword)
            .Include(f => f.Annotation)
            .Where(f => list.Contains(f.Id))
            .ToListAsync(ct));
    }

    /// <summary>Apaga thumbnails de arquivos (para regeneração).</summary>
    public async Task DeleteThumbnailsAsync(IEnumerable<long> fileIds,
        CancellationToken ct = default)
    {
        if (Options is null) return;
        var ids = fileIds.ToList();
        await using var ctx = CreateContext();
        var thumbs = await ctx.Thumbnails
            .Where(t => ids.Contains(t.FileItemId)).ToListAsync(ct);
        if (thumbs.Count == 0) return;
        ctx.Thumbnails.RemoveRange(thumbs);
        await ctx.SaveChangesAsync(ct);
    }

    /// <summary>Pasta catalogada por id (com Volume carregado).</summary>
    /// <summary>Volume pelo caminho-raiz (usado para resolver provider no re-scan).</summary>
    public async Task<CatalogVolume?> GetVolumeByRootAsync(string rootPath,
        CancellationToken ct = default)
    {
        if (Options is null) return null;
        await using var ctx = CreateContext();
        return await ctx.Volumes.FirstOrDefaultAsync(v => v.RootPath == rootPath, ct);
    }

    public async Task<CatalogFolder?> GetFolderAsync(long folderId, CancellationToken ct = default)
    {
        if (Options is null) return null;
        await using var ctx = CreateContext();
        return await ctx.Folders.Include(f => f.Volume)
            .FirstOrDefaultAsync(f => f.Id == folderId, ct);
    }

    /// <summary>Arquivos con una keyword concreta (nodo del árbol).</summary>
    public async Task<List<FileItem>> GetFilesByKeywordAsync(string keyword,
        CancellationToken ct = default)
    {
        if (Options is null) return [];
        var kw = keyword.Trim().ToLowerInvariant();
        await using var ctx = CreateContext();
        return Enabled(await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.Thumbnail)
            .Where(f => f.FileKeywords.Any(fk => fk.Keyword.Name == kw))
            .OrderBy(f => f.Name)
            .ToListAsync(ct));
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
            .Include(f => f.Thumbnail)
            .Where(f => f.Name.Contains(term)
                || f.FileKeywords.Any(fk => fk.Keyword.Name.Contains(term))
                || ctx.Annotations.Any(a => a.FileItemId == f.Id && a.Text.Contains(term)))
            .OrderBy(f => f.Name)
            .Take(2000)
            .ToListAsync(ct);
        return Enabled(files);
    }

    /// <summary>Busca avançada por critérios estruturados (AND entre os campos).</summary>
    public async Task<List<FileItem>> SearchFilesAsync(SearchCriteria c,
        CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        var q = ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.Thumbnail)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(c.Term))
        {
            var term = c.Term.Trim();
            q = q.Where(f => f.Name.Contains(term)
                || f.FileKeywords.Any(fk => fk.Keyword.Name.Contains(term))
                || ctx.Annotations.Any(a => a.FileItemId == f.Id && a.Text.Contains(term)));
        }
        if (!string.IsNullOrWhiteSpace(c.NameLike))
            q = q.Where(f => f.Name.Contains(c.NameLike!));
        if (c.Kind.HasValue)
            q = q.Where(f => f.Kind == c.Kind.Value);
        if (c.MinRating.HasValue)
            q = q.Where(f => f.Rating >= c.MinRating.Value);
        if (!string.IsNullOrWhiteSpace(c.ColorLabel))
            q = q.Where(f => f.ColorLabel == c.ColorLabel);
        if (c.Flag.HasValue)
            q = q.Where(f => f.Flag == c.Flag.Value);
        if (!string.IsNullOrWhiteSpace(c.Keyword))
            q = q.Where(f => f.FileKeywords.Any(fk => fk.Keyword.Name == c.Keyword));
        if (c.MinSize.HasValue) q = q.Where(f => f.Size >= c.MinSize.Value);
        if (c.MaxSize.HasValue) q = q.Where(f => f.Size <= c.MaxSize.Value);
        if (c.ModifiedFrom.HasValue) q = q.Where(f => f.ModifiedUtc >= c.ModifiedFrom.Value);
        if (c.ModifiedTo.HasValue) q = q.Where(f => f.ModifiedUtc <= c.ModifiedTo.Value);
        if (!string.IsNullOrWhiteSpace(c.FieldName))
            q = q.Where(f => f.FieldValues.Any(v =>
                v.UserField.Name == c.FieldName &&
                (c.FieldValue == null || v.Value!.Contains(c.FieldValue))));

        return Enabled(await q.OrderBy(f => f.Name).Take(2000).ToListAsync(ct));
    }

    /// <summary>Arquivos com metadados GPS (para o mapa interativo).</summary>
    public async Task<List<FileItem>> GetGpsFilesAsync(CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return Enabled(await ctx.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Where(f => f.MetadataJson != null && f.MetadataJson.Contains("GPS Latitude"))
            .ToListAsync(ct));
    }

    /// <summary>Arquivos com rostos detectados por IA (MetadataJson.faces).</summary>
    public async Task<List<FileItem>> GetFilesWithFacesAsync(CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return Enabled(await ctx.Files
            .Include(f => f.Thumbnail)
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Where(f => f.MetadataJson != null && f.MetadataJson.Contains("\"faces\":"))
            .OrderBy(f => f.Name).Take(5000)
            .ToListAsync(ct));
    }

    /// <summary>Aplica o filtro de formatos desabilitados (Opções → Formatos).</summary>
    private static List<FileItem> Enabled(List<FileItem> items)
        => FormatFilter.Enabled(items, f => f.Extension);

    public async Task<List<FileItem>> GetFilesAsync(long folderId, CancellationToken ct = default)
    {
        if (Options is null) return [];
        await using var ctx = CreateContext();
        return Enabled(await ctx.Files
            .Include(f => f.Thumbnail)
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .Include(f => f.FileKeywords).ThenInclude(fk => fk.Keyword)
            .Where(f => f.FolderId == folderId)
            .OrderBy(f => f.Name)
            .ToListAsync(ct));
    }
}
