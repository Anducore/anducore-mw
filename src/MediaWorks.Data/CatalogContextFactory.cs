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
            // Oracle/MySQL: providers EF Core adicionados na Fase 8
            // (Oracle.EntityFrameworkCore / Pomelo.EntityFrameworkCore.MySql)
            default:
                throw new NotSupportedException(
                    $"Provider {options.Provider} ainda não suportado nesta versão.");
        }
        return b.Options;
    }

    public static CatalogContext Create(CatalogOptions options) => new(BuildOptions(options));

    /// <summary>Cria o catálogo (schema) se não existir.</summary>
    public static async Task EnsureCreatedAsync(CatalogOptions options, CancellationToken ct = default)
    {
        await using var ctx = Create(options);
        await ctx.Database.EnsureCreatedAsync(ct);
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
