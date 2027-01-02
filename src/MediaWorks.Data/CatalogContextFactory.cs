using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Data;

/// <summary>Cria contextos configurados para o provider/connection do catálogo aberto.</summary>
public static class CatalogContextFactory
{
    public static DbContextOptions<CatalogContext> BuildOptions(CatalogOptions options)
    {
        var b = new DbContextOptionsBuilder<CatalogContext>();
        switch (options.Provider)
        {
            case CatalogProvider.SqlServer:
                b.UseSqlServer(options.ConnectionString);
                break;
            case CatalogProvider.PostgreSql:
                b.UseNpgsql(options.ConnectionString);
                break;
            case CatalogProvider.MySql:
                b.UseMySql(options.ConnectionString, ServerVersion.AutoDetect(
                    options.ConnectionString));
                break;
            case CatalogProvider.Oracle:
                b.UseOracle(options.ConnectionString);
                break;
            case CatalogProvider.Sqlite:
                b.UseSqlite(SqliteDataSource.NormalizeConnectionString(
                    options.ConnectionString));
                break;
            default:
                throw new NotSupportedException(
                    $"Provider {options.Provider} não suportado.");
        }
        return b.Options;
    }

    public static CatalogContext Create(CatalogOptions options) => new(BuildOptions(options));

    /// <summary>Cria o catálogo (schema) se não existir e aplica patches idempotentes.</summary>
    public static async Task EnsureCreatedAsync(CatalogOptions options, CancellationToken ct = default)
    {
        await using var ctx = Create(options);
        await ctx.Database.EnsureCreatedAsync(ct);
        await ApplySchemaPatchesAsync(ctx, options.Provider, ct);
    }

    /// <summary>Alterações de schema pós-EnsureCreated (idempotentes, por provider).</summary>
    private static async Task ApplySchemaPatchesAsync(
        CatalogContext ctx, CatalogProvider provider, CancellationToken ct)
    {
        var patches = provider switch
        {
            CatalogProvider.SqlServer =>
            [
                """IF COL_LENGTH('Thumbnails','AvgColor') IS NULL ALTER TABLE [Thumbnails] ADD [AvgColor] int NULL""",
                """IF COL_LENGTH('Galleries','RuleJson') IS NULL ALTER TABLE [Galleries] ADD [RuleJson] nvarchar(max) NULL""",
                """IF OBJECT_ID('CatalogSessions','U') IS NULL CREATE TABLE [CatalogSessions] ([Id] nvarchar(64) NOT NULL PRIMARY KEY, [MachineName] nvarchar(256) NOT NULL DEFAULT '', [UserName] nvarchar(256) NOT NULL DEFAULT '', [AppVersion] nvarchar(64) NULL, [StartedUtc] datetime2 NOT NULL, [HeartbeatUtc] datetime2 NOT NULL)""",
                """IF COL_LENGTH('Files','EmbeddingJson') IS NULL ALTER TABLE [Files] ADD [EmbeddingJson] nvarchar(max) NULL""",
            ],
            CatalogProvider.PostgreSql =>
            [
                """ALTER TABLE "Thumbnails" ADD COLUMN IF NOT EXISTS "AvgColor" integer""",
                """ALTER TABLE "Galleries" ADD COLUMN IF NOT EXISTS "RuleJson" text""",
                """CREATE TABLE IF NOT EXISTS "CatalogSessions" ("Id" varchar(64) PRIMARY KEY, "MachineName" varchar(256) NOT NULL DEFAULT '', "UserName" varchar(256) NOT NULL DEFAULT '', "AppVersion" varchar(64) NULL, "StartedUtc" timestamp NOT NULL, "HeartbeatUtc" timestamp NOT NULL)""",
                """ALTER TABLE "Files" ADD COLUMN IF NOT EXISTS "EmbeddingJson" text""",
            ],
            CatalogProvider.MySql => [], // EnsureCreated cria o schema completo
            CatalogProvider.Oracle => [],
            CatalogProvider.Sqlite =>
            [
                // WAL é propriedade persistente do arquivo — leitores durante writes
                """PRAGMA journal_mode=WAL""",
            ],
            _ => Array.Empty<string>(),
        };
        foreach (var sql in patches)
            await ctx.Database.ExecuteSqlRawAsync(sql, ct);
    }

    /// <summary>Testa se o catálogo/servidor está acessível.</summary>
    public static async Task<bool> CanConnectAsync(CatalogOptions options, CancellationToken ct = default)
    {
        try
        {
            await using var ctx = Create(options);
            return await ctx.Database.CanConnectAsync(ct);
        }
        catch
        {
            return false;
        }
    }
}
