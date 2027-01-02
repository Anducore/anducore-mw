using MediaWorks.Core.Entities;
using MediaWorks.Services.Thumbnails;
using SkiaSharp;
using Xunit;

namespace MediaWorks.Tests;

public class PreviewRenderTests
{
    private static byte[] Png(int w, int h)
    {
        using var bmp = new SKBitmap(w, h);
        bmp.Erase(new SKColor(0x40, 0x80, 0xC0));
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static FileItem File(string ext, FileKind kind = FileKind.Image) =>
        new() { Name = "foto." + ext, Extension = ext, Kind = kind };

    [Fact]
    public async Task Render_RasterGrande_DevolveJpegComEscala()
    {
        var bytes = Png(800, 600);

        var jpeg = await PreviewRenderService.RenderAsync(File("png"), bytes, 400);

        Assert.NotNull(jpeg);
        using var decoded = SKBitmap.Decode(jpeg);
        Assert.Equal(400, decoded.Width);
        Assert.Equal(300, decoded.Height);
    }

    [Fact]
    public async Task Render_MaxSideMaiorQueOriginal_NaoAmplia()
    {
        var bytes = Png(800, 600);

        var jpeg = await PreviewRenderService.RenderAsync(File("png"), bytes, 1600);

        Assert.NotNull(jpeg);
        using var decoded = SKBitmap.Decode(jpeg);
        Assert.Equal(800, decoded.Width); // scale cap = 1 — nunca inventa pixels
    }

    [Fact]
    public async Task Render_FormatoIndecodavel_DevolveNull()
    {
        var jpeg = await PreviewRenderService.RenderAsync(
            File("bin", FileKind.Other), [], 800);

        Assert.Null(jpeg);
    }

    [Fact]
    public async Task Render_Svg_RenderizaEmTamanhoPedido()
    {
        var svg = System.Text.Encoding.UTF8.GetBytes(
            "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='50'>" +
            "<rect width='100' height='50' fill='#c00'/></svg>");

        var jpeg = await PreviewRenderService.RenderAsync(
            File("svg", FileKind.Vector), svg, 500);

        Assert.NotNull(jpeg);
        using var decoded = SKBitmap.Decode(jpeg);
        Assert.Equal(500, decoded.Width);
        Assert.Equal(250, decoded.Height);
    }
}
