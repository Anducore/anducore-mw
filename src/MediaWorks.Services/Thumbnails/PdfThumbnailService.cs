using Docnet.Core;
using Docnet.Core.Models;
using SkiaSharp;

namespace MediaWorks.Services.Thumbnails;

/// <summary>Renderiza a primeira página de PDFs via PDFium (Docnet.Core).</summary>
public static class PdfThumbnailService
{
    /// <summary>Renderiza a página 0 do PDF dentro de maxSide×maxSide.</summary>
    public static SKBitmap? Render(byte[] bytes, int maxSide)
    {
        try
        {
            // render em ~2x o alvo para nitidez, depois reduz
            using var doc = DocLib.Instance.GetDocReader(bytes,
                new PageDimensions(maxSide * 2, maxSide * 2));
            using var page = doc.GetPageReader(0);
            var raw = page.GetImage(); // BGRA
            var w = page.GetPageWidth();
            var h = page.GetPageHeight();
            if (raw.Length == 0 || w <= 0 || h <= 0) return null;

            var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
            System.Runtime.InteropServices.Marshal.Copy(raw, 0, bmp.GetPixels(), raw.Length);
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
