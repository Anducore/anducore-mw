using MediaWorks.Core.Entities;
using MediaWorks.Core.Tasks;
using MediaWorks.Data;
using MediaWorks.Services.Migration;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

public class MigrationTests
{
    private static DbContextOptions<CatalogContext> Opts(string name) =>
        new DbContextOptionsBuilder<CatalogContext>().UseInMemoryDatabase(name).Options;

    [Fact]
    public async Task MigracaoCopiaTudoERemapeiaIds()
    {
        var src = Opts($"mig_src_{Guid.NewGuid():N}");
        var dst = Opts($"mig_dst_{Guid.NewGuid():N}");

        // seed: volume → pasta raiz → subpasta → arquivo completo
        await using (var c = new CatalogContext(src))
        {
            var vol = new CatalogVolume
            { Kind = VolumeKind.Local, Label = "HD", RootPath = "/x", SerialOrEndpoint = "s" };
            var root = new CatalogFolder { Volume = vol, Name = "r", RelativePath = "" };
            var sub = new CatalogFolder { Volume = vol, Parent = root, Name = "s", RelativePath = "s" };
            var file = new FileItem
            {
                Folder = sub, Name = "a.jpg", Extension = "jpg",
                Kind = FileKind.Image, Size = 1, Rating = 4,
                Thumbnail = new Thumbnail { Data = [1, 2, 3], Width = 4, Height = 4 },
                Annotation = new Annotation { Text = "nota" }
            };
            var kw = new Keyword { Name = "praia" };
            c.Keywords.Add(kw);
            c.Files.Add(file);
            await c.SaveChangesAsync();
            c.FileKeywords.Add(new FileKeyword { FileItemId = file.Id, KeywordId = kw.Id });
            var gal = new Gallery { Name = "g" };
            c.Galleries.Add(gal);
            gal.Items.Add(new GalleryItem { FileItemId = file.Id, SortOrder = 1 });
            var uf = new UserField { Name = "campo", DataType = "text" };
            c.UserFields.Add(uf);
            c.FileFieldValues.Add(new FileFieldValue
            { UserFieldId = uf.Id, FileItemId = file.Id, Value = "v1" });
            c.SavedSearches.Add(new SavedSearch { Name = "s1", CriteriaJson = "{}" });
            await c.SaveChangesAsync();
        }

        // sanity: seed gravou tudo?
        await using (var c = new CatalogContext(src))
        {
            Assert.Equal(1, await c.GalleryItems.CountAsync());
            Assert.Equal(1, await c.FileFieldValues.CountAsync());
            var g = await c.Galleries.AsNoTracking().Include(x => x.Items).SingleAsync();
            Assert.Single(g.Items);
        }

        var task = new TaskItem { Name = "mig", Kind = TaskKind.Export };
        await new CatalogMigrationService().MigrateAsync(src, dst, task, CancellationToken.None);

        await using var dc = new CatalogContext(dst);
        Assert.Equal(1, await dc.Volumes.CountAsync());
        Assert.Equal(2, await dc.Folders.CountAsync());
        Assert.Equal(1, await dc.Files.CountAsync());
        Assert.Equal(1, await dc.Thumbnails.CountAsync());
        Assert.Equal(1, await dc.Annotations.CountAsync());
        Assert.Equal(1, await dc.Keywords.CountAsync());
        Assert.Equal(1, await dc.FileKeywords.CountAsync());
        Assert.Equal(1, await dc.Galleries.CountAsync());
        Assert.Equal(1, await dc.GalleryItems.CountAsync());
        Assert.Equal(1, await dc.UserFields.CountAsync());
        Assert.Equal(1, await dc.FileFieldValues.CountAsync());
        Assert.Equal(1, await dc.SavedSearches.CountAsync());

        // integridade remapeada: arquivo aponta para a pasta nova da árvore nova
        var f = await dc.Files.Include(x => x.Folder).ThenInclude(x => x!.Parent)
            .SingleAsync();
        Assert.Equal("s", f.Folder.Name);
        Assert.Equal("r", f.Folder.Parent!.Name);
        Assert.Equal(4, f.Rating);
        Assert.Contains("concluída", task.Detail);
    }
}
