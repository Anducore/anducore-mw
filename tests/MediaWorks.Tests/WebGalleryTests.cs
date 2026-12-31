using MediaWorks.Core.Entities;
using MediaWorks.Services;
using Xunit;

namespace MediaWorks.Tests;

public class WebGalleryTests
{
    [Fact]
    public async Task Export_GeraIndexThumbsEFull()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mw_gal_" + Guid.NewGuid().ToString("N"));
        var srcDir = Path.Combine(dir, "src");
        Directory.CreateDirectory(srcDir);
        var srcFile = Path.Combine(srcDir, "foto.jpg");
        await File.WriteAllBytesAsync(srcFile, new byte[] { 1, 2, 3 });

        var file = new FileItem
        {
            Name = "foto.jpg",
            Rating = 4,
            Thumbnail = new Thumbnail { Data = new byte[] { 9, 9 } },
            FileKeywords = { new FileKeyword { Keyword = new Keyword { Name = "praia" } } }
        };

        var svc = new WebGalleryService();
        var index = await svc.ExportAsync(
            [(file, file.Thumbnail.Data, ct => Task.FromResult<Stream>(File.OpenRead(srcFile)))],
            Path.Combine(dir, "out"), "Minha galeria");

        Assert.True(File.Exists(index));
        var html = await File.ReadAllTextAsync(index);
        Assert.Contains("Minha galeria", html);
        Assert.Contains("foto.jpg", html);
        Assert.Contains("praia", html);
        Assert.True(File.Exists(Path.Combine(dir, "out", "full", "img0001.jpg")));
        Assert.True(File.Exists(Path.Combine(dir, "out", "thumbs", "img0001.png")));

        Directory.Delete(dir, true);
    }
}
