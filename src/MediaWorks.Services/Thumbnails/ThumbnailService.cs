using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services.Plugins;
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

            // plugins cobrem formatos que os built-ins não conhecem — tentam primeiro
            var pluginThumb = await PluginFallbackAsync(ctx, file, bytes, ct);
            if (pluginThumb is not null) return pluginThumb;

            if (file.Kind == FileKind.Font)
                return await TryFontSpecimenAsync(ctx, file, bytes);

            if (file.Kind == FileKind.Vector)
            {
                var ext = file.Extension.ToLowerInvariant();
                using SKBitmap? vec = ext switch
                {
                    "svg" => SvgThumbnailService.Render(bytes, MaxSide),
                    "svgz" => SvgThumbnailService.Render(
                        DecompressGzip(bytes), MaxSide),
                    "wmf" or "emf" when OperatingSystem.IsWindows()
                        => MetafileThumbnailService.Render(bytes, MaxSide),
                    _ => null,
                };
                if (vec is null) return null;
                file.Width = vec.Width;
                file.Height = vec.Height;
                return await EncodeThumbAsync(ctx, file, vec);
            }

            if (file.Kind == FileKind.Model3D)
            {
                using var model = Model3DThumbnailService.Render(
                    "." + file.Extension, bytes, MaxSide);
                if (model is null) return null;
                using var bitmap3d = model;
                return await EncodeThumbAsync(ctx, file, bitmap3d);
            }

            if (file.Kind == FileKind.Raw)
            {
                ExtractMetadata(file, bytes); // MetadataExtractor lê EXIF de RAW
                using var raw = RawThumbnailService.Render(bytes, MaxSide);
                if (raw is null) return null;
                file.Width = raw.Width;
                file.Height = raw.Height;
                return await EncodeThumbAsync(ctx, file, raw);
            }

            if (file.Extension.Equals("pdf", StringComparison.OrdinalIgnoreCase))
            {
                using var pdf = PdfThumbnailService.Render(bytes, MaxSide);
                if (pdf is null) return null;
                return await EncodeThumbAsync(ctx, file, pdf);
            }

            using var bitmap = SKBitmap.Decode(bytes)
                ?? MagickThumbnailService.Render(bytes, MaxSide); // PSD/AVIF/JP2…
            if (bitmap is null) return null;

            ExtractMetadata(file, bytes);

            file.Width = bitmap.Width;
            file.Height = bitmap.Height;

            var scale = Math.Min(1f, (float)MaxSide / Math.Max(bitmap.Width, bitmap.Height));
            var w = Math.Max(1, (int)(bitmap.Width * scale));
            var h = Math.Max(1, (int)(bitmap.Height * scale));

            return await EncodeThumbAsync(ctx, file, bitmap);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null; // formato não decodável por este gerador — fica sem thumb
        }
    }

    /// <summary>
    /// Fallback: pergunta aos renderers de plugin se algum cobre o formato;
    /// plugin devolve imagem codificada (png/jpeg/webp) — decodificamos aqui.
    /// </summary>
    private async Task<Thumbnail?> PluginFallbackAsync(
        CatalogContext ctx, FileItem file, byte[] bytes, CancellationToken ct)
    {
        var renderer = PluginRegistry.FindRenderer(
            file.Extension.ToLowerInvariant(), file.Kind);
        if (renderer is null) return null;
        try
        {
            var data = await renderer.RenderAsync(
                new MemoryStream(bytes), MaxSide, ct);
            if (data is null) return null;
            using var bmp = SKBitmap.Decode(data);
            if (bmp is null) return null;
            file.Width = bmp.Width;
            file.Height = bmp.Height;
            return await EncodeThumbAsync(ctx, file, bmp);
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return null; }
    }

    internal static byte[] DecompressGzip(byte[] bytes)
    {
        try
        {
            using var gz = new System.IO.Compression.GZipStream(
                new MemoryStream(bytes), System.IO.Compression.CompressionMode.Decompress);
            using var ms = new MemoryStream();
            gz.CopyTo(ms);
            return ms.ToArray();
        }
        catch { return bytes; } // .svgz sem gzip — tenta como texto mesmo
    }

    internal static async Task<Thumbnail?> EncodeThumbAsync(
        CatalogContext ctx, FileItem file, SKBitmap bitmap)
    {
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
        thumb.AvgColor = ComputeAvgColor(bitmap);

        if (file.Thumbnail is null)
            ctx.Thumbnails.Add(thumb);
        await Task.CompletedTask;
        return thumb;
    }

    /// <summary>Renderiza um specimen ("AaBb" + nome) para arquivos de fonte.</summary>
    private static Task<Thumbnail?> TryFontSpecimenAsync(
        CatalogContext ctx, FileItem file, byte[] bytes)
    {
        using var data = SKData.CreateCopy(bytes);
        using var typeface = SKTypeface.FromData(data);
        if (typeface is null) return Task.FromResult<Thumbnail?>(null);

        const int w = MaxSide, h = MaxSide;
        using var surface = SKSurface.Create(new SKImageInfo(w, h));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(0x25, 0x25, 0x26));

        using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };

        var family = typeface.FamilyName ?? file.Name;
        using (var font = new SKFont(typeface, 22))
        {
            using var namePaint = new SKPaint { Color = new SKColor(0x99, 0x99, 0x99) };
            canvas.DrawText(Truncate(font, family, w - 24), 12, 30, SKTextAlign.Left,
                font, namePaint);
        }

        using (var font = new SKFont(typeface, 64))
            canvas.DrawText("AaBb", 12, 118, SKTextAlign.Left, font, paint);

        using (var font = new SKFont(typeface, 26))
            canvas.DrawText("CcDdEeFf 0123456789", 12, 168, SKTextAlign.Left, font, paint);

        using (var font = new SKFont(typeface, 18))
        {
            using var lorem = new SKPaint { Color = new SKColor(0xBB, 0xBB, 0xBB) };
            canvas.DrawText(Truncate(font,
                "The quick brown fox jumps over the lazy dog", w - 24),
                12, 210, SKTextAlign.Left, font, lorem);
            canvas.DrawText(Truncate(font,
                "Rápido cão marrom 0123456789", w - 24),
                12, 238, SKTextAlign.Left, font, lorem);
        }

        using var image = surface.Snapshot();
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 85);

        var thumb = file.Thumbnail ?? new Thumbnail { FileItem = file };
        thumb.Width = w;
        thumb.Height = h;
        thumb.Data = encoded.ToArray();
        thumb.MimeType = "image/jpeg";
        thumb.CreatedUtc = DateTime.UtcNow;
        if (file.Thumbnail is null)
            ctx.Thumbnails.Add(thumb);
        file.MetadataJson ??= System.Text.Json.JsonSerializer.Serialize(
            new Dictionary<string, string> { ["Font.Family"] = family });
        return Task.FromResult<Thumbnail?>(thumb);
    }

    private static string Truncate(SKFont font, string text, float maxWidth)
    {
        if (font.MeasureText(text) <= maxWidth) return text;
        while (text.Length > 4 && font.MeasureText(text + "…") > maxWidth)
            text = text[..^1];
        return text + "…";
    }

    /// <summary>Decodifica um stream de imagem e retorna JPEG de thumbnail (≤256px).</summary>
    public static byte[]? DecodeThumbData(Stream source)
    {
        try
        {
            using var bitmap = SKBitmap.Decode(source);
            if (bitmap is null) return null;
            var scale = Math.Min(1f, (float)MaxSide / Math.Max(bitmap.Width, bitmap.Height));
            var w = Math.Max(1, (int)(bitmap.Width * scale));
            var h = Math.Max(1, (int)(bitmap.Height * scale));
            using var scaled = bitmap.Resize(
                new SKImageInfo(w, h), new SKSamplingOptions(SKFilterMode.Linear));
            using var image = SKImage.FromBitmap(scaled);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 80);
            return data.ToArray();
        }
        catch { return null; }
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

    /// <summary>Cor média em 0xRRGGBB (amostra 8×8).</summary>
    public static int ComputeAvgColor(SKBitmap source)
    {
        using var g = source.Resize(new SKImageInfo(8, 8), new SKSamplingOptions(SKFilterMode.Linear));
        long r = 0, gg = 0, b = 0;
        for (var y = 0; y < 8; y++)
            for (var x = 0; x < 8; x++)
            {
                var p = g.GetPixel(x, y);
                r += p.Red; gg += p.Green; b += p.Blue;
            }
        r /= 64; gg /= 64; b /= 64;
        return (int)((r << 16) | (gg << 8) | b);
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
