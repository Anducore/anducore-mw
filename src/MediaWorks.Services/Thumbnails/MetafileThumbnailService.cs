using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using SkiaSharp;

namespace MediaWorks.Services.Thumbnails;

/// <summary>Renderiza metarquivos WMF/EMF para bitmap via GDI+ (Windows).</summary>
[SupportedOSPlatform("windows")]
public static class MetafileThumbnailService
{
    /// <summary>Renderiza o metarquivo dentro de maxSide×maxSide (fundo branco).</summary>
    public static SKBitmap? Render(byte[] bytes, int maxSide)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            using var mf = new Metafile(ms);
            var bounds = mf.GetMetafileHeader().Bounds;
            var w = Math.Max(1, bounds.Width);
            var h = Math.Max(1, bounds.Height);
            var scale = (float)maxSide / Math.Max(w, h);
            var bw = Math.Max(1, (int)(w * scale));
            var bh = Math.Max(1, (int)(h * scale));

            using var bitmap = new Bitmap(bw, bh, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.White);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var dest = bounds.Width <= 0 || bounds.Height <= 0
                    ? new Rectangle(0, 0, bw, bh)
                    : new RectangleF(
                        -bounds.X * scale, -bounds.Y * scale,
                        w * scale, h * scale);
                g.DrawImage(mf, dest);
            }
            using var png = new MemoryStream();
            bitmap.Save(png, ImageFormat.Png);
            return SKBitmap.Decode(png.ToArray());
        }
        catch
        {
            return null;
        }
    }
}
