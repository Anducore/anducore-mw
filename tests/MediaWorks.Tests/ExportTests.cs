using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace MediaWorks.Tests;

public class ExportTests
{
    [Fact]
    public async Task ExportJsonEscreveEstruturaCompleta()
    {
        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"exp_{Guid.NewGuid():N}").Options;
        await using (var ctx = new CatalogContext(options))
        {
            var vol = new CatalogVolume
            { Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s" };
            var folder = new CatalogFolder { Volume = vol, Name = "f", RelativePath = "f" };
            var file = new FileItem
            {
                Folder = folder, Name = "a.jpg", Extension = "jpg",
                Kind = FileKind.Image, Rating = 4, Size = 100
            };
            file.FileKeywords.Add(new FileKeyword { Keyword = new Keyword { Name = "kw1" } });
            file.Annotation = new Annotation { Text = "nota" };
            ctx.Files.Add(file);
            ctx.Galleries.Add(new Gallery { Name = "g1" });
            ctx.SavedSearches.Add(new SavedSearch { Name = "s1", CriteriaJson = "{}" });
            ctx.UserFields.Add(new UserField { Name = "Campo", DataType = "text" });
            await ctx.SaveChangesAsync();
        }

        var path = Path.Combine(Path.GetTempPath(), $"mwexp_{Guid.NewGuid():N}.json");
        try
        {
            await new CatalogExportService(options).ExportJsonAsync(path);
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(path));
            var root = doc.RootElement;
            Assert.Equal("MediaWorks", root.GetProperty("app").GetString());
            Assert.Single(root.GetProperty("volumes").EnumerateArray());
            var file = root.GetProperty("files").EnumerateArray().Single();
            Assert.Equal("a.jpg", file.GetProperty("Name").GetString());
            Assert.Equal("kw1", file.GetProperty("keywords")[0].GetString());
            Assert.Equal("nota", file.GetProperty("annotation").GetString());
        }
        finally { File.Delete(path); }
    }
}
