using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

/// <summary>
/// Integração real contra PostgreSQL no WSL (host 172.22.x.x ou localhost).
/// Passa silenciosamente quando o servidor não responde.
/// </summary>
public class PostgresIntegrationTests
{
    private const string Hosts = "localhost;Host=172.22.104.19";

    private static CatalogOptions MasterOpts(string host) =>
        new(CatalogProvider.PostgreSql,
            $"Host={host};Port=5432;Database=postgres;Username=mw;Password=mw");

    private static CatalogOptions TestOpts(string host) =>
        new(CatalogProvider.PostgreSql,
            $"Host={host};Port=5432;Database=mediaworks_test;Username=mw;Password=mw");

    [Fact]
    public async Task CriaCatalogoEUpsertaArquivos()
    {
        var host = Environment.GetEnvironmentVariable("MW_PG_HOST") ?? "localhost";
        if (!await CatalogContextFactory.CanConnectAsync(MasterOpts(host)))
            return; // PostgreSQL ausente — nada a testar nesta máquina

        // banco de teste dedicado (idempotente)
        var opts = TestOpts(host);
        await using (var m = CatalogContextFactory.Create(MasterOpts(host)))
        {
            await m.Database.ExecuteSqlRawAsync(
                "DROP DATABASE IF EXISTS mediaworks_test WITH (FORCE)");
            // CREATE DATABASE exige autocommit — Npgsql executa cada statement
            await m.Database.ExecuteSqlRawAsync("CREATE DATABASE mediaworks_test OWNER mw");
        }

        var svc = new CatalogService();
        await svc.CreateAsync(opts);

        await using (var ctx = CatalogContextFactory.Create(opts))
        {
            ctx.Files.Add(new FileItem
            {
                Folder = new CatalogFolder
                {
                    Volume = new CatalogVolume
                    {
                        Kind = VolumeKind.Local, Label = "HD",
                        RootPath = "/x", SerialOrEndpoint = "s"
                    },
                    Name = "f", RelativePath = "f"
                },
                Name = "a.jpg", Extension = "jpg", Kind = FileKind.Image, Size = 1
            });
            await ctx.SaveChangesAsync();
        }

        var vols = await svc.GetVolumesAsync();
        Assert.Single(vols);
        Assert.Single(vols[0].Folders);
        svc.Close();
    }
}
