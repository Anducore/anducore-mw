using MediaWorks.Core.Entities;
using MediaWorks.Services.Plugins;
using SkiaSharp;

namespace MediaWorks.Services.Thumbnails;

/// <summary>
/// Renderiza o arquivo original para JPEG em tamanho arbitrário — preview
/// ampliado do painel de detalhes. Mesma cadeia de decodificadores do
/// <see cref="ThumbnailService"/>, mas sem tocar entidades/banco.
/// </summary>
public static class PreviewRenderService
{
    /// <summary>
    /// Devolve JPEG com lado máximo <paramref name="maxSide"/>, ou null se o
    /// formato não for decodável (vídeos ficam com a thumbnail gravada).
    /// </summary>
    public static async Task<byte[]?> RenderAsync(
        FileItem file, byte[] bytes, int maxSide, CancellationToken ct = default)
    {
        try
        {
            var ext = file.Extension.ToLowerInvariant();
            SKBitmap? bmp = null;

            // plugins primeiro — mesmo critério da geração de thumbnails
            var renderer = PluginRegistry.FindRenderer(ext, file.Kind);
            if (renderer is not null)
            {
                var data = await renderer.RenderAsync(
                    new MemoryStream(bytes), maxSide, ct);
                if (data is not null) bmp = SKBitmap.Decode(data);
            }

            bmp ??= file.Kind switch
            {
                FileKind.Vector => ext switch
                {
                    "svg" => SvgThumbnailService.Render(bytes, maxSide),
                    "svgz" => SvgThumbnailService.Render(
                        ThumbnailService.DecompressGzip(bytes), maxSide),
                    "wmf" or "emf" when OperatingSystem.IsWindows()
                        => MetafileThumbnailService.Render(bytes, maxSide),
                    _ => null,
                },
                FileKind.Model3D => Model3DThumbnailService.Render("." + ext, bytes, maxSide),
                FileKind.Raw => RawThumbnailService.Render(bytes, maxSide),
                _ when ext == "pdf" => PdfThumbnailService.Render(bytes, maxSide),
                _ => SKBitmap.Decode(bytes) ?? MagickThumbnailService.Render(bytes, maxSide),
            };

            if (bmp is null) return null;
            using (bmp)
            {
                var scale = Math.Min(1f, (float)maxSide / Math.Max(bmp.Width, bmp.Height));
                var w = Math.Max(1, (int)(bmp.Width * scale));
                var h = Math.Max(1, (int)(bmp.Height * scale));
                using var scaled = bmp.Resize(
                    new SKImageInfo(w, h), new SKSamplingOptions(SKFilterMode.Linear));
                using var image = SKImage.FromBitmap(scaled);
                using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 88);
                return jpeg.ToArray();
            }
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null; // não decodável — mantém a thumbnail gravada
        }
    }
}
