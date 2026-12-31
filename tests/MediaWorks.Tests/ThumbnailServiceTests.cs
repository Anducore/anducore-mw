using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services.Thumbnails;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace MediaWorks.Tests;

public class ThumbnailServiceTests
{
    private static CatalogContext NewContext() => new(
        new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"test_{Guid.NewGuid():N}")
            .Options);

    private static MemoryStream TestPng(int w = 800, int h = 600)
    {
        var bmp = new SKBitmap(w, h);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                bmp.SetPixel(x, y, new SKColor((byte)(x % 255), (byte)(y % 255), 128));
        using var img = SKImage.FromBitmap(bmp);
        return new MemoryStream(img.Encode(SKEncodedImageFormat.Png, 100).ToArray());
    }

    [Fact]
    public async Task GeraThumbnailComDimensoesEPHash()
    {
        await using var ctx = NewContext();
        var volume = new CatalogVolume { Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s" };
        var folder = new CatalogFolder { Volume = volume, Name = "f", RelativePath = "f" };
        var file = new FileItem
        {
            Folder = folder, Name = "a.png", Extension = "png",
            Kind = FileKind.Image, Size = 100
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();

        var svc = new ThumbnailService();
        using var png = TestPng();
        var thumb = await svc.GenerateAsync(ctx, file, png);
        await ctx.SaveChangesAsync();

        Assert.NotNull(thumb);
        Assert.Equal(256, Math.Max(thumb!.Width, thumb.Height));
        Assert.Equal("image/jpeg", thumb.MimeType);
        Assert.True(thumb.Data.Length > 0);
        Assert.NotNull(thumb.PHash);
        Assert.Equal(800, file.Width);
        Assert.Equal(600, file.Height);
    }

    [Fact]
    public async Task FormatoInvalidoRetornaNullSemQuebrar()
    {
        await using var ctx = NewContext();
        var file = new FileItem
        {
            Folder = new CatalogFolder
            {
                Volume = new CatalogVolume { Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s" },
                Name = "f", RelativePath = "f"
            },
            Name = "x.bin", Extension = "bin", Kind = FileKind.Other, Size = 4
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();

        var svc = new ThumbnailService();
        var thumb = await svc.GenerateAsync(ctx, file, new MemoryStream([0xDE, 0xAD, 0xBE, 0xEF]));
        Assert.Null(thumb);
    }

    [Fact]
    public void HammingDistanceBasico()
    {
        Assert.Equal(0, ThumbnailService.HammingDistance(0xFF, 0xFF));
        Assert.Equal(1, ThumbnailService.HammingDistance(0b1, 0b0));
        Assert.Equal(64, ThumbnailService.HammingDistance(0, ulong.MaxValue));
    }
}

public class FontThumbnailTests
{
    [Fact]
    public async Task FonteGeraSpecimen()
    {
        var fontsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        var ttf = Directory.Exists(fontsDir)
            ? Directory.EnumerateFiles(fontsDir, "*.ttf").FirstOrDefault() : null;
        if (ttf is null) return; // sem fontes no ambiente

        var options = new DbContextOptionsBuilder<MediaWorks.Data.CatalogContext>()
            .UseInMemoryDatabase($"font_{Guid.NewGuid():N}").Options;
        await using var ctx = new MediaWorks.Data.CatalogContext(options);
        var file = new MediaWorks.Core.Entities.FileItem
        {
            Name = Path.GetFileName(ttf), Extension = ".ttf",
            Kind = MediaWorks.Core.Entities.FileKind.Font,
            Folder = new MediaWorks.Core.Entities.CatalogFolder
            {
                Name = "f", RelativePath = "f",
                Volume = new MediaWorks.Core.Entities.CatalogVolume
                { Kind = MediaWorks.Core.Entities.VolumeKind.Local, Label = "v",
                  RootPath = "/x", SerialOrEndpoint = "s" }
            }
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();

        var svc = new MediaWorks.Services.Thumbnails.ThumbnailService();
        await using var src = File.OpenRead(ttf);
        var thumb = await svc.GenerateAsync(ctx, file, src);

        Assert.NotNull(thumb);
        Assert.True(thumb!.Data.Length > 500); // JPEG renderizado
        Assert.Equal(256, thumb.Width);
    }
}

public class SvgThumbnailTests
{
    [Fact]
    public void RenderizaSvgSimples()
    {
        var svg = """<svg xmlns="http://www.w3.org/2000/svg" width="100" height="50"><rect width="100" height="50" fill="#ff0000"/></svg>"""u8.ToArray();
        using var bmp = MediaWorks.Services.Thumbnails.SvgThumbnailService.Render(svg, 256);
        Assert.NotNull(bmp);
        Assert.Equal(256, bmp!.Width);
        Assert.Equal(128, bmp.Height);
        Assert.Equal(new SkiaSharp.SKColor(255, 0, 0), bmp.GetPixel(10, 10));
    }

    [Fact]
    public void SvgInvalidoRetornaNull()
    {
        var bmp = MediaWorks.Services.Thumbnails.SvgThumbnailService.Render(
            "não é svg"u8.ToArray(), 256);
        Assert.Null(bmp);
    }
}

public class PdfThumbnailTests
{
    [Fact]
    public void RenderizaPrimeiraPaginaPdf()
    {
        var pdf = "%PDF-1.4\n" +
            "1 0 obj <</Type/Catalog/Pages 2 0 R>> endobj\n" +
            "2 0 obj <</Type/Pages/Kids[3 0 R]/Count 1>> endobj\n" +
            "3 0 obj <</Type/Page/Parent 2 0 R/MediaBox[0 0 200 100]" +
            "/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>> endobj\n" +
            "4 0 obj <</Length 44>>stream\n" +
            "BT /F1 24 Tf 20 50 Td (Ola) Tj ET\n" +
            "endstream endobj\n" +
            "5 0 obj <</Type/Font/Subtype/Type1/BaseFont/Helvetica>> endobj\n" +
            "trailer <</Root 1 0 R>>\n%%EOF";
        var bmp = MediaWorks.Services.Thumbnails.PdfThumbnailService.Render(
            System.Text.Encoding.ASCII.GetBytes(pdf), 256);
        Assert.NotNull(bmp);
        Assert.True(bmp!.Width >= 200);
        // texto "Ola" deve produzir pixels escuros na página branca
        Assert.Contains(bmp.Pixels, p => p.Red < 100);
        bmp.Dispose();
    }

    [Fact]
    public void PdfInvalidoRetornaNull()
    {
        var bmp = MediaWorks.Services.Thumbnails.PdfThumbnailService.Render(
            "não é pdf"u8.ToArray(), 256);
        Assert.Null(bmp);
    }
}

public class RawThumbnailTests
{
    [Fact]
    public void RenderizaDngReal()
    {
        var dng = @"C:\dev\Anducore\MW\_setup\faces-e2e\sample.dng";
        if (!File.Exists(dng)) return; // amostra opcional (87KB, repo skia)
        var bmp = MediaWorks.Services.Thumbnails.RawThumbnailService.Render(
            File.ReadAllBytes(dng), 256);
        Assert.NotNull(bmp);
        Assert.True(bmp!.Width > 0);
        bmp.Dispose();
    }
}

public class MagickThumbnailTests
{
    [Theory]
    [InlineData("Psd")]
    [InlineData("Avif")]
    [InlineData("Jp2")]
    public void RenderizaFormatoEspecial(string fmt)
    {
        // gera o arquivo com o próprio ImageMagick e lê de volta
        ImageMagick.MagickFormat format = Enum.Parse<ImageMagick.MagickFormat>(fmt);
        using var mi = new ImageMagick.MagickImage(
            ImageMagick.MagickColors.Tomato, 24, 12);
        mi.Format = format;
        var bytes = mi.ToByteArray();

        using var bmp = MediaWorks.Services.Thumbnails.MagickThumbnailService
            .Render(bytes, 256);
        Assert.NotNull(bmp);
        Assert.Equal(256, bmp!.Width);
        Assert.Equal(128, bmp.Height);
        var p = bmp.GetPixel(10, 10);
        Assert.True(p.Red > 150, $"pixel esperava tomate, veio {p}");
    }
}
