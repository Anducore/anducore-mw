using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

public class CatalogDeleteTests
{
    private static (CatalogService svc, DbContextOptions<CatalogContext> options) NewService()
    {
        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"del_{Guid.NewGuid():N}")
            .Options;
        return (new CatalogService(options), options);
    }

    private static async Task<CatalogVolume> SeedTreeAsync(
        DbContextOptions<CatalogContext> options)
    {
        await using var ctx = new CatalogContext(options);
        var vol = new CatalogVolume
        { Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s" };
        var root = new CatalogFolder { Volume = vol, Name = "v", RelativePath = "" };
        var sub = new CatalogFolder { Volume = vol, Parent = root, Name = "sub", RelativePath = "sub" };
        var subsub = new CatalogFolder { Volume = vol, Parent = sub, Name = "deep", RelativePath = "sub/deep" };
        ctx.Files.Add(new FileItem { Folder = subsub, Name = "a.jpg", Extension = "jpg", Kind = FileKind.Image, Size = 1 });
        ctx.Files.Add(new FileItem { Folder = root, Name = "b.jpg", Extension = "jpg", Kind = FileKind.Image, Size = 1 });
        await ctx.SaveChangesAsync();
        return vol;
    }

    [Fact]
    public async Task DeleteFolder_RemoveSubarvore()
    {
        var (svc, options) = NewService();
        var vol = await SeedTreeAsync(options);
        await using var ctx = new CatalogContext(options);
        var sub = await ctx.Folders.FirstAsync(f => f.RelativePath == "sub");

        await svc.DeleteFolderAsync(sub.Id);

        Assert.Equal(1, await ctx.Folders.CountAsync()); // sobra só a raiz
        Assert.Equal(1, await ctx.Files.CountAsync());   // só o arquivo da raiz
        Assert.Single(await ctx.Volumes.ToListAsync());
    }

    [Fact]
    public async Task DeleteVolume_RemoveTudo()
    {
        var (svc, options) = NewService();
        var vol = await SeedTreeAsync(options);

        await svc.DeleteVolumeAsync(vol.Id);

        await using var ctx = new CatalogContext(options);
        Assert.Equal(0, await ctx.Volumes.CountAsync());
        Assert.Equal(0, await ctx.Folders.CountAsync());
        Assert.Equal(0, await ctx.Files.CountAsync());
    }
}
