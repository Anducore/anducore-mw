using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

public class CatalogServiceOrgTests
{
    private static (CatalogService svc, DbContextOptions<CatalogContext> options) NewService()
    {
        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"org_{Guid.NewGuid():N}")
            .Options;
        return (new CatalogService(options), options);
    }

    private static async Task<long> SeedFileAsync(DbContextOptions<CatalogContext> options, string name)
    {
        await using var ctx = new CatalogContext(options);
        var file = new FileItem
        {
            Folder = new CatalogFolder
            {
                Volume = new CatalogVolume
                {
                    Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s"
                },
                Name = "f", RelativePath = "f"
            },
            Name = name, Extension = "jpg", Kind = FileKind.Image, Size = 1
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();
        return file.Id;
    }

    [Fact]
    public async Task SetRatingAtualizaTodosOsArquivos()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "a.jpg");
        var id2 = await SeedFileAsync(options, "b.jpg");

        await svc.SetRatingAsync([id1, id2], 4);

        await using var ctx = new CatalogContext(options);
        Assert.Equal(2, await ctx.Files.CountAsync(f => f.Rating == 4));
    }

    [Fact]
    public async Task AddKeywordsCriaELigaSemDuplicar()
    {
        var (svc, options) = NewService();
        var id = await SeedFileAsync(options, "a.jpg");

        await svc.AddKeywordsAsync([id], ["viagem", "Viagem", " praia "]);
        await svc.AddKeywordsAsync([id], ["viagem"]); // repetida — não duplica

        await using var ctx = new CatalogContext(options);
        Assert.Equal(2, await ctx.Keywords.CountAsync());
        Assert.Equal(2, await ctx.FileKeywords.CountAsync(fk => fk.FileItemId == id));
    }

    [Fact]
    public async Task AnnotationCriaEAtualiza()
    {
        var (svc, options) = NewService();
        var id = await SeedFileAsync(options, "a.jpg");

        await svc.SetAnnotationAsync(id, "primeira nota");
        Assert.Equal("primeira nota", await svc.GetAnnotationAsync(id));

        await svc.SetAnnotationAsync(id, "nota editada");
        Assert.Equal("nota editada", await svc.GetAnnotationAsync(id));
        await using var ctx = new CatalogContext(options);
        Assert.Equal(1, await ctx.Annotations.CountAsync());
    }

    [Fact]
    public async Task BuscaEncontraPorNomeKeywordEAnotacao()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "praia.jpg");
        var id2 = await SeedFileAsync(options, "montanha.png");
        await svc.AddKeywordsAsync([id2], ["viagem"]);
        await svc.SetAnnotationAsync(id2, "foto do pôr do sol");

        Assert.Single(await svc.SearchFilesAsync("praia"));
        Assert.Single(await svc.SearchFilesAsync("viagem"));
        Assert.Single(await svc.SearchFilesAsync("pôr"));
        Assert.Empty(await svc.SearchFilesAsync("inexistente"));
        Assert.Empty(await svc.SearchFilesAsync("   "));
    }

    [Fact]
    public async Task GaleriasCriamAdicionamSemDuplicarELeEmOrdem()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "a.jpg");
        var id2 = await SeedFileAsync(options, "b.jpg");

        var gal = await svc.CreateGalleryAsync("Favoritas");
        Assert.NotNull(gal);

        await svc.AddToGalleryAsync(gal!.Id, [id1, id2]);
        await svc.AddToGalleryAsync(gal.Id, [id1]); // duplicata ignorada

        var files = await svc.GetGalleryFilesAsync(gal.Id);
        Assert.Equal(2, files.Count);
        Assert.Equal("a.jpg", files[0].Name); // SortOrder crescente

        var list = await svc.GetGalleriesAsync();
        Assert.Single(list);
        Assert.Equal("Favoritas", list[0].Name);
    }

    [Fact]
    public async Task OperacoesSemCatalogoNaoFalham()
    {
        var svc = new CatalogService(new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"org_{Guid.NewGuid():N}").Options);
        svc.Close();
        await svc.SetRatingAsync([1], 3);
        await svc.AddKeywordsAsync([1], ["x"]);
        Assert.Null(await svc.GetAnnotationAsync(1));
    }
}
