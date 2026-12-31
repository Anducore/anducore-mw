using System.IO.Compression;
using MediaWorks.Services;
using SkiaSharp;
using Xunit;

namespace MediaWorks.Tests;

public class ZipBrowseTests
{
    [Fact]
    public void ZipListaImagensComThumbs()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mw_zip_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var zipPath = Path.Combine(dir, "fotos.zip");

        // PNG real gerado via SkiaSharp
        using var bmp = new SKBitmap(40, 30);
        bmp.Erase(SKColors.Red);
        using var img = SKImage.FromBitmap(bmp);
        var png = img.Encode(SKEncodedImageFormat.Png, 90).ToArray();

        using (var fs = File.Create(zipPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var e1 = zip.CreateEntry("foto1.png");
            using (var s = e1.Open()) s.Write(png);
            var e2 = zip.CreateEntry("sub/foto2.png");
            using (var s = e2.Open()) s.Write(png);
            zip.CreateEntry("notas.txt"); // ignorado (não-imagem)
        }

        var items = ZipBrowseService.ReadEntries(zipPath);
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.NotNull(i.Thumbnail?.Data));
        Assert.Contains(items, i => i.Name.EndsWith("foto1.png"));

        Directory.Delete(dir, true);
    }
}
