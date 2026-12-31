using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

/// <summary>
/// Integração real contra SQL Server LocalDB — passa silenciosamente
/// quando a instância não existe (máquinas de dev sem LocalDB).
/// </summary>
public class LocalDbIntegrationTests
{
    private static readonly CatalogOptions Options =
        new(CatalogProvider.SqlServer,
            @"Server=(localdb)\MSSQLLocalDB;Database=MediaWorksTest;Integrated Security=true;MultipleActiveResultSets=true");

    [Fact]
    public async Task CriaCatalogoEUpsertaArquivos()
    {
        // checa o servidor (master), não o banco — MediaWorksTest ainda não existe
        var master = new CatalogOptions(CatalogProvider.SqlServer,
            @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true");
        if (!await CatalogContextFactory.CanConnectAsync(master))
            return; // LocalDB ausente — nada a testar nesta máquina

        var svc = new CatalogService();
        await svc.CreateAsync(Options); // EnsureCreated no LocalDB real

        await using (var ctx = CatalogContextFactory.Create(Options))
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

        var files = await svc.GetVolumesAsync();
        Assert.Single(files);
        Assert.Single(files[0].Folders);

        // limpeza: derruba o banco de teste
        await using var drop = CatalogContextFactory.Create(
            new CatalogOptions(CatalogProvider.SqlServer,
                @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true"));
        await drop.Database.ExecuteSqlRawAsync(
            "ALTER DATABASE MediaWorksTest SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE MediaWorksTest");
        svc.Close();
    }
}
