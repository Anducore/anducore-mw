using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

/// <summary>
/// Integração real contra MariaDB/MySQL no WSL.
/// Passa silenciosamente quando o servidor não responde.
/// </summary>
public class MySqlIntegrationTests
{
    private static CatalogOptions MasterOpts(string host) =>
        new(CatalogProvider.MySql,
            $"Server={host};Port=3306;Database=mysql;Uid=mw;Pwd=mw");

    private static CatalogOptions TestOpts(string host) =>
        new(CatalogProvider.MySql,
            $"Server={host};Port=3306;Database=mediaworks_test;Uid=mw;Pwd=mw");

    [Fact]
    public async Task CriaCatalogoEUpsertaArquivos()
    {
        var host = Environment.GetEnvironmentVariable("MW_MYSQL_HOST") ?? "localhost";
        if (!await CatalogContextFactory.CanConnectAsync(MasterOpts(host)))
            return; // servidor ausente — nada a testar nesta máquina

        var opts = TestOpts(host);
        await using (var m = CatalogContextFactory.Create(MasterOpts(host)))
        {
            await m.Database.ExecuteSqlRawAsync("DROP DATABASE IF EXISTS mediaworks_test");
            await m.Database.ExecuteSqlRawAsync(
                "CREATE DATABASE mediaworks_test CHARACTER SET utf8mb4");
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
