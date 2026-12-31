using MediaWorks.Core.Entities;
using MediaWorks.Data;
using SkiaSharp;

namespace MediaWorks.Services.Thumbnails;

/// <summary>
/// Gera thumbnails (SkiaSharp) e perceptual hash (aHash 64-bit) para arquivos do catálogo.
/// </summary>
public class ThumbnailService
{
    public const int MaxSide = 256;

    /// <summary>Gera o thumbnail de um arquivo a partir de um stream de leitura.</summary>
    public async Task<Thumbnail?> GenerateAsync(
        CatalogContext ctx, FileItem file, Stream source, CancellationToken ct = default)
    {
        try
        {
            using var ms = new MemoryStream();
            await source.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();

            using var bitmap = SKBitmap.Decode(bytes);
            if (bitmap is null) return null;

            ExtractMetadata(file, bytes);

            file.Width = bitmap.Width;
            file.Height = bitmap.Height;

            var scale = Math.Min(1f, (float)MaxSide / Math.Max(bitmap.Width, bitmap.Height));
            var w = Math.Max(1, (int)(bitmap.Width * scale));
            var h = Math.Max(1, (int)(bitmap.Height * scale));

            using var scaled = bitmap.Resize(
                new SKImageInfo(w, h), new SKSamplingOptions(SKFilterMode.Linear));
            using var image = SKImage.FromBitmap(scaled);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 80);

            var thumb = file.Thumbnail ?? new Thumbnail { FileItem = file };
            thumb.Width = w;
            thumb.Height = h;
            thumb.Data = data.ToArray();
            thumb.MimeType = "image/jpeg";
            thumb.CreatedUtc = DateTime.UtcNow;
            thumb.PHash = ComputeAHash(bitmap);

            if (file.Thumbnail is null)
                ctx.Thumbnails.Add(thumb);
            await Task.CompletedTask;
            return thumb;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null; // formato não decodável por este gerador — fica sem thumb
        }
    }

    /// <summary>Extrai EXIF/IPTC/XMP via MetadataExtractor → FileItem.MetadataJson.</summary>
    private static void ExtractMetadata(FileItem file, byte[] bytes)
    {
        try
        {
            var dirs = MetadataExtractor.ImageMetadataReader.ReadMetadata(
                new MemoryStream(bytes));
            var dict = new Dictionary<string, string>();
            var count = 0;
            foreach (var d in dirs)
                foreach (var t in d.Tags)
                {
                    if (count >= 200) break;
                    dict[$"{d.Name}.{t.Name}"] = t.Description ?? "";
                    count++;
                }
            file.MetadataJson = System.Text.Json.JsonSerializer.Serialize(dict);
        }
        catch { /* sem metadados legíveis */ }
    }

    /// <summary>aHash 8×8: bit = 1 se pixel acima da média. Base para busca de duplicatas.</summary>
    public static ulong ComputeAHash(SKBitmap source)
    {
        using var g = source.Resize(new SKImageInfo(8, 8), new SKSamplingOptions(SKFilterMode.Linear));
        var pixels = new float[64];
        for (var y = 0; y < 8; y++)
            for (var x = 0; x < 8; x++)
            {
                var p = g.GetPixel(x, y);
                pixels[y * 8 + x] = 0.299f * p.Red + 0.587f * p.Green + 0.114f * p.Blue;
            }

        var avg = pixels.Average();
        ulong hash = 0;
        for (var i = 0; i < 64; i++)
            if (pixels[i] >= avg) hash |= 1UL << i;
        return hash;
    }

    /// <summary>Distância de Hamming entre hashes (0 = idênticos).</summary>
    public static int HammingDistance(ulong a, ulong b)
    {
        var x = a ^ b;
        var d = 0;
        while (x != 0) { d += (int)(x & 1); x >>= 1; }
        return d;
    }
}
