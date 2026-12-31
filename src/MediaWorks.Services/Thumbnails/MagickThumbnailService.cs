using ImageMagick;
using SkiaSharp;

namespace MediaWorks.Services.Thumbnails;

/// <summary>
/// Fallback de decodificação via ImageMagick (Magick.NET): PSD, AVIF, HEIC,
/// JPEG2000, JXL, TIFF multipage, ICO e outros formatos que SkiaSharp/WIC
/// não cobrem.
/// </summary>
public static class MagickThumbnailService
{
    /// <summary>Renderiza a primeira página/quadro dentro de maxSide×maxSide.</summary>
    public static SKBitmap? Render(byte[] bytes, int maxSide)
    {
        try
        {
            using var images = new MagickImageCollection(bytes);
            var frame = images.OrderByDescending(f => (long)f.Width * f.Height)
                .First(); // ICO/multipage: maior quadro
            frame.Resize(new MagickGeometry((uint)maxSide, (uint)maxSide)
            { IgnoreAspectRatio = false });
            var pixels = frame.GetPixels().ToByteArray("BGRA");
            if (pixels is null) return null;
            var bmp = new SKBitmap((int)frame.Width, (int)frame.Height,
                SKColorType.Bgra8888, SKAlphaType.Premul);
            System.Runtime.InteropServices.Marshal.Copy(
                pixels, 0, bmp.GetPixels(), pixels.Length);
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
