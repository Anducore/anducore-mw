using Sdcb.LibRaw;
using SkiaSharp;

namespace MediaWorks.Services.Thumbnails;

/// <summary>
/// Thumbnails de RAW de câmera (CR2/CR3/NEF/ARW/DNG/ORF/RW2…) via LibRaw.
/// Caminho rápido: JPEG preview embutido no arquivo; fallback: demosaic
/// completo (dcraw) quando não há preview.
/// </summary>
public static class RawThumbnailService
{
    /// <summary>Gera bitmap do RAW. Tenta o preview embutido; senão processa.</summary>
    public static SKBitmap? Render(byte[] bytes, int maxSide)
    {
        try
        {
            using var ctx = RawContext.FromBuffer(bytes);

            // preview embutido (quase todos os RAW têm JPEG dentro)
            try
            {
                ctx.UnpackThumbnail(0);
                using var thumb = ctx.MakeDcrawMemoryThumbnail();
                var bmp = FromProcessedImage(thumb);
                if (bmp is not null) return bmp;
            }
            catch { /* sem preview — processa de verdade */ }

            ctx.Unpack();
            ctx.DcrawProcess();
            using var image = ctx.MakeDcrawMemoryImage();
            return FromProcessedImage(image);
        }
        catch
        {
            return null;
        }
    }

    private static SKBitmap? FromProcessedImage(ProcessedImage img)
    {
        if (img.ImageType == ProcessedImageType.Jpeg)
            return SKBitmap.Decode(img.AsSpan<byte>().ToArray());
        if (img.ImageType != ProcessedImageType.Bitmap) return null;

        var w = img.Width; var h = img.Height;
        if (w <= 0 || h <= 0) return null;
        var data = img.AsSpan<byte>();
        var ch = img.Channels;
        var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque);

        if (img.Bits == 16)
        {
            // RGB 16-bit → 8-bit (byte alto)
            var i = 0;
            for (var p = 0; p < w * h; p++)
            {
                var r = data[i + 1]; var g = data[i + 3]; var b = data[i + 5];
                i += ch * 2;
                bmp.SetPixel(p % w, p / w,
                    new SKColor(r, g, b, 255));
            }
        }
        else if (ch >= 3)
        {
            var i = 0;
            for (var p = 0; p < w * h; p++)
            {
                bmp.SetPixel(p % w, p / w,
                    new SKColor(data[i], data[i + 1], data[i + 2], 255));
                i += ch;
            }
        }
        else
        {
            for (var p = 0; p < w * h; p++)
            {
                var v = data[p];
                bmp.SetPixel(p % w, p / w, new SKColor(v, v, v, 255));
            }
        }
        return bmp;
    }
}
