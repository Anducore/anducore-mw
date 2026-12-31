using MediaWorks.Core.Entities;
using MediaWorks.Data;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

public class CatalogContextTests
{
    private static CatalogContext NewContext() => new(
        new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"test_{Guid.NewGuid():N}")
            .Options);

    [Fact]
    public async Task SalvaERecuperaVolumeComPastaEArquivo()
    {
        await using var ctx = NewContext();
        var volume = new CatalogVolume
        {
            Kind = VolumeKind.Local, Label = "HD", RootPath = "/mnt",
            SerialOrEndpoint = "ABC123"
        };
        var folder = new CatalogFolder { Volume = volume, Name = "Fotos", RelativePath = "Fotos" };
        var file = new FileItem
        {
            Folder = folder, Name = "a.jpg", Extension = "jpg",
            Kind = FileKind.Image, Size = 1234, Rating = 5
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();

        await using var ctx2 = ctx;
        var loaded = await ctx2.Files
            .Include(f => f.Folder).ThenInclude(f => f.Volume)
            .SingleAsync();

        Assert.Equal("a.jpg", loaded.Name);
        Assert.Equal("Fotos", loaded.Folder.Name);
        Assert.Equal("/mnt", loaded.Folder.Volume.RootPath);
        Assert.Equal((byte)5, loaded.Rating);
    }

    [Fact]
    public async Task KeywordsEGaleriasLigamAArquivos()
    {
        await using var ctx = NewContext();
        var file = new FileItem
        {
            Folder = new CatalogFolder
            {
                Volume = new CatalogVolume { Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s" },
                Name = "f", RelativePath = "f"
            },
            Name = "a.jpg", Extension = "jpg", Kind = FileKind.Image, Size = 1
        };
        var kw = new Keyword { Name = "viagem" };
        ctx.FileKeywords.Add(new FileKeyword { FileItem = file, Keyword = kw });
        ctx.Galleries.Add(new Gallery
        {
            Name = "Favoritas",
            Items = { new GalleryItem { FileItem = file, SortOrder = 0 } }
        });
        await ctx.SaveChangesAsync();

        var loaded = await ctx.Files
            .Include(f => f.FileKeywords).ThenInclude(fk => fk.Keyword)
            .Include(f => f.GalleryItems)
            .SingleAsync();
        Assert.Equal("viagem", loaded.FileKeywords.Single().Keyword.Name);
        Assert.Single(loaded.GalleryItems);
    }
}
