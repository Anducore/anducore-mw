using SkiaSharp;
using Svg.Skia;

namespace MediaWorks.Services.Thumbnails;

/// <summary>Renderiza SVG (vetores) para bitmap via Svg.Skia.</summary>
public static class SvgThumbnailService
{
    /// <summary>Renderiza o SVG em bitmap dentro de maxSide×maxSide (fundo transparente).</summary>
    public static SKBitmap? Render(byte[] svgBytes, int maxSide)
    {
        try
        {
            var svg = new SKSvg();
            using var ms = new MemoryStream(svgBytes);
            var pic = svg.Load(ms);
            if (pic?.CullRect is not { } rect || rect.Width <= 0 || rect.Height <= 0)
                return null;

            var scale = (float)maxSide / Math.Max(rect.Width, rect.Height);
            var w = Math.Max(1, (int)Math.Ceiling(rect.Width * scale));
            var h = Math.Max(1, (int)Math.Ceiling(rect.Height * scale));

            var bitmap = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(scale);
            canvas.Translate(-rect.Left, -rect.Top);
            canvas.DrawPicture(pic);
            canvas.Flush();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }
}
