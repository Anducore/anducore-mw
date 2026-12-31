using MediaWorks.Core.Catalog;
using MediaWorks.Core.Entities;
using MediaWorks.Core.Storage;
using MediaWorks.Data;
using MediaWorks.Services.Thumbnails;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace MediaWorks.Services.Editing;

/// <summary>
/// Operações de edição de imagem (rotacionar, converter, redimensionar) que
/// mantêm disco e catálogo sincronizados. Apenas para volumes com CanWrite.
/// </summary>
public class ImageEditService
{
    public static SKEncodedImageFormat FormatFor(string ext) => ext.ToLowerInvariant() switch
    {
        "png" => SKEncodedImageFormat.Png,
        "webp" => SKEncodedImageFormat.Webp,
        "bmp" => SKEncodedImageFormat.Bmp,
        "gif" => SKEncodedImageFormat.Gif,
        _ => SKEncodedImageFormat.Jpeg,
    };

    /// <summary>Rotaciona a imagem no próprio arquivo (90/180/270 graus CW) e atualiza o catálogo.</summary>
    public async Task<bool> RotateAsync(CatalogContext ctx, IStorageProvider storage,
        FileItem file, int degrees, CancellationToken ct = default)
    {
        file = await TrackAsync(ctx, file, ct) ?? file;
        var bmp = await DecodeAsync(storage, file, ct);
        if (bmp is null) return false;
        using (bmp)
        {
            degrees = ((degrees % 360) + 360) % 360;
            if (degrees == 0) return true;
            using var rotated = Rotate(bmp, degrees);
            await EncodeAndWriteAsync(storage, file, rotated, FormatFor(file.Extension), ct);
        }
        await RefreshCatalogAsync(ctx, storage, file, ct);
        return true;
    }

    /// <summary>Converte formato: grava novo arquivo (base.ext) na mesma pasta e o cataloga.</summary>
    public async Task<FileItem?> ConvertAsync(CatalogContext ctx, IStorageProvider storage,
        FileItem file, string targetExt, int quality = 90, CancellationToken ct = default)
    {
        file = await TrackAsync(ctx, file, ct) ?? file;
        var bmp = await DecodeAsync(storage, file, ct);
        if (bmp is null) return null;
        using (bmp)
        {
            var newName = Path.GetFileNameWithoutExtension(file.Name) + "." + targetExt;
            var newPath = Path.Combine(
                Path.GetDirectoryName(AbsPath(file)) ?? "", newName);
            if (newPath.Equals(AbsPath(file), StringComparison.OrdinalIgnoreCase))
                return null; // mesmo formato — sem conversão

            await EncodeAndWritePathAsync(storage, newPath, bmp, FormatFor(targetExt), quality, ct);
            return await RegisterConvertedAsync(ctx, storage, file, newPath, newName, ct);
        }
    }

    /// <summary>Redimensiona (mantém proporção se só um lado for dado) gravando cópia "_WxH".</summary>
    public async Task<FileItem?> ResizeCopyAsync(CatalogContext ctx, IStorageProvider storage,
        FileItem file, int? width, int? height, CancellationToken ct = default)
    {
        file = await TrackAsync(ctx, file, ct) ?? file;
        var bmp = await DecodeAsync(storage, file, ct);
        if (bmp is null) return null;
        using (bmp)
        {
            var (w, h) = Fit(bmp.Width, bmp.Height, width, height);
            if (w == bmp.Width && h == bmp.Height) return null;
            using var scaled = bmp.Resize(new SKImageInfo(w, h),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

            var newName = $"{Path.GetFileNameWithoutExtension(file.Name)}_{w}x{h}.{file.Extension}";
            var newPath = Path.Combine(Path.GetDirectoryName(AbsPath(file)) ?? "", newName);
            await EncodeAndWritePathAsync(storage, newPath, scaled,
                FormatFor(file.Extension), 90, ct);
            return await RegisterConvertedAsync(ctx, storage, file, newPath, newName, ct);
        }
    }

    /// <summary>Aplica marca d'água de texto (canto inferior direito) no próprio arquivo.</summary>
    public async Task<bool> WatermarkAsync(CatalogContext ctx, IStorageProvider storage,
        FileItem file, string text, float opacity = 0.6f, CancellationToken ct = default)
    {
        file = await TrackAsync(ctx, file, ct) ?? file;
        var bmp = await DecodeAsync(storage, file, ct);
        if (bmp is null) return false;
        using (bmp)
        {
            var alpha = (byte)(255 * Math.Clamp(opacity, 0f, 1f));
            var fontSize = Math.Max(14f, bmp.Height * 0.045f);
            var margin = bmp.Height * 0.025f;
            using var canvas = new SKCanvas(bmp);
            using var font = new SKFont(SKTypeface.Default, fontSize);
            var textW = font.MeasureText(text);
            var x = bmp.Width - textW - margin;
            var y = bmp.Height - margin;
            using var shadow = new SKPaint
            { Color = new SKColor(0, 0, 0, (byte)(alpha * 0.7f)), IsAntialias = true };
            using var paint = new SKPaint
            { Color = new SKColor(255, 255, 255, alpha), IsAntialias = true };
            canvas.DrawText(text, x + 1.5f, y + 1.5f, SKTextAlign.Left, font, shadow);
            canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
            await EncodeAndWriteAsync(storage, file, bmp, FormatFor(file.Extension), ct);
        }
        await RefreshCatalogAsync(ctx, storage, file, ct);
        return true;
    }

    /// <summary>Recorta a imagem no próprio arquivo (retângulo em pixels) e atualiza o catálogo.</summary>
    public async Task<bool> CropAsync(CatalogContext ctx, IStorageProvider storage,
        FileItem file, int x, int y, int w, int h, CancellationToken ct = default)
    {
        file = await TrackAsync(ctx, file, ct) ?? file;
        var bmp = await DecodeAsync(storage, file, ct);
        if (bmp is null) return false;
        using (bmp)
        {
            x = Math.Clamp(x, 0, bmp.Width - 1);
            y = Math.Clamp(y, 0, bmp.Height - 1);
            w = Math.Clamp(w, 1, bmp.Width - x);
            h = Math.Clamp(h, 1, bmp.Height - y);
            if (w == bmp.Width && h == bmp.Height) return true; // nada a cortar
            using var cropped = new SKBitmap(w, h);
            if (!bmp.ExtractSubset(cropped, new SKRectI(x, y, x + w, y + h)))
                return false;
            await EncodeAndWriteAsync(storage, file, cropped,
                FormatFor(file.Extension), ct);
        }
        await RefreshCatalogAsync(ctx, storage, file, ct);
        return true;
    }

    /// <summary>Filtros simples aplicados no próprio arquivo (grayscale, sepia, invert).</summary>
    public async Task<bool> ApplyFilterAsync(CatalogContext ctx, IStorageProvider storage,
        FileItem file, string filter, CancellationToken ct = default)
    {
        file = await TrackAsync(ctx, file, ct) ?? file;
        var bmp = await DecodeAsync(storage, file, ct);
        if (bmp is null) return false;
        using (bmp)
        {
            var cm = filter switch
            {
                "grayscale" => SKColorFilter.CreateColorMatrix(new float[]
                {
                    0.2126f,0.7152f,0.0722f,0,0,
                    0.2126f,0.7152f,0.0722f,0,0,
                    0.2126f,0.7152f,0.0722f,0,0,
                    0,0,0,1,0,
                }),
                "sepia" => SKColorFilter.CreateColorMatrix(new float[]
                {
                    0.393f,0.769f,0.189f,0,0,
                    0.349f,0.686f,0.168f,0,0,
                    0.272f,0.534f,0.131f,0,0,
                    0,0,0,1,0,
                }),
                "invert" => SKColorFilter.CreateColorMatrix(new float[]
                {
                    -1,0,0,0,255,
                    0,-1,0,0,255,
                    0,0,-1,0,255,
                    0,0,0,1,0,
                }),
                // brilho/contraste em passos fixos (±32 / ×1.25)
                "brighten" => TranslateMatrix(32f),
                "darken" => TranslateMatrix(-32f),
                "contrastup" => ContrastMatrix(1.25f),
                "contrastdown" => ContrastMatrix(0.8f),
                _ => null,
            };
            if (cm is not null)
            {
                using (cm)
                {
                    using var paint = new SKPaint { ColorFilter = cm };
                    using var canvas = new SKCanvas(bmp);
                    canvas.DrawPaint(paint);
                }
            }
            else if (filter is "sharpen" or "blur")
            {
                using var imf = filter == "sharpen"
                    ? SKImageFilter.CreateMatrixConvolution(
                        new SKSizeI(3, 3), new float[]
                        { 0, -1, 0, -1, 5, -1, 0, -1, 0 },
                        gain: 1f, bias: 0f,
                        new SKPointI(1, 1), SKShaderTileMode.Clamp, false)
                    : SKImageFilter.CreateBlur(2f, 2f);
                using var srcBmp = bmp.Copy();
                using var paint = new SKPaint { ImageFilter = imf };
                using var canvas = new SKCanvas(bmp);
                canvas.Clear(SKColors.Transparent);
                canvas.DrawBitmap(srcBmp, 0, 0, paint);
            }
            else if (filter == "autolevels")
            {
                AutoLevels(bmp);
            }
            else return false;
            await EncodeAndWriteAsync(storage, file, bmp, FormatFor(file.Extension), ct);
        }
        await RefreshCatalogAsync(ctx, storage, file, ct);
        return true;
    }

    /// <summary>Matriz de translação RGB (brilho).</summary>
    private static SKColorFilter TranslateMatrix(float t)
        => SKColorFilter.CreateColorMatrix(new float[]
        {
            1,0,0,0,t,  0,1,0,0,t,  0,0,1,0,t,  0,0,0,1,0,
        });

    /// <summary>Matriz de contraste (escala em torno de 128).</summary>
    private static SKColorFilter ContrastMatrix(float c)
    {
        var t = 128f * (1f - c);
        return SKColorFilter.CreateColorMatrix(new float[]
        {
            c,0,0,0,t,  0,c,0,0,t,  0,0,c,0,t,  0,0,0,1,0,
        });
    }

    /// <summary>Alongamento de histograma por canal (auto-levels).</summary>
    private static void AutoLevels(SKBitmap bmp)
    {
        var px = bmp.Pixels;
        byte minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0;
        foreach (var p in px)
        {
            if (p.Red < minR) minR = p.Red; if (p.Red > maxR) maxR = p.Red;
            if (p.Green < minG) minG = p.Green; if (p.Green > maxG) maxG = p.Green;
            if (p.Blue < minB) minB = p.Blue; if (p.Blue > maxB) maxB = p.Blue;
        }
        if (maxR <= minR && maxG <= minG && maxB <= minB) return; // imagem plana
        for (var i = 0; i < px.Length; i++)
        {
            var p = px[i];
            px[i] = new SKColor(
                Stretch(p.Red, minR, maxR), Stretch(p.Green, minG, maxG),
                Stretch(p.Blue, minB, maxB), p.Alpha);
        }
        bmp.Pixels = px;
        static byte Stretch(byte v, byte min, byte max)
            => max <= min ? v : (byte)Math.Clamp((v - min) * 255 / (max - min), 0, 255);
    }

    // ---------- internos ----------

    /// <summary>
    /// Re-anexa o FileItem ao contexto mantendo a mesma referência quando possível
    /// (entidades vindas de outro ctx). Retorna a instância rastreada.
    /// </summary>
    private static Task<FileItem?> TrackAsync(CatalogContext ctx, FileItem file,
        CancellationToken ct)
    {
        var tracked = ctx.ChangeTracker.Entries<FileItem>()
            .FirstOrDefault(e => e.Entity.Id == file.Id)?.Entity;
        if (tracked is not null) return Task.FromResult<FileItem?>(tracked);
        ctx.Attach(file); // anexa o grafo (Folder/Volume/Thumbnail) como Unchanged
        return Task.FromResult<FileItem?>(file);
    }

    public static string AbsPath(FileItem f) => Path.Combine(
        f.Folder.Volume.RootPath,
        f.Folder.RelativePath.Replace('/', Path.DirectorySeparatorChar),
        f.Name);

    private static async Task<SKBitmap?> DecodeAsync(IStorageProvider storage, FileItem file,
        CancellationToken ct)
    {
        try
        {
            await using var s = await storage.OpenReadAsync(AbsPath(file), ct);
            using var ms = new MemoryStream();
            await s.CopyToAsync(ms, ct);
            return SKBitmap.Decode(ms.ToArray());
        }
        catch { return null; }
    }

    private static SKBitmap Rotate(SKBitmap src, int degrees)
    {
        var (w, h) = degrees is 90 or 270 ? (src.Height, src.Width) : (src.Width, src.Height);
        var dst = new SKBitmap(w, h);
        using var canvas = new SKCanvas(dst);
        canvas.Translate(w / 2f, h / 2f);
        canvas.RotateDegrees(degrees);
        canvas.Translate(-src.Width / 2f, -src.Height / 2f);
        canvas.DrawBitmap(src, 0, 0);
        return dst;
    }

    private static (int w, int h) Fit(int sw, int sh, int? w, int? h)
    {
        if (w is null && h is null) return (sw, sh);
        if (w is null) return (Math.Max(1, sw * h!.Value / sh), h!.Value);
        if (h is null) return (w.Value, Math.Max(1, sh * w.Value / sw));
        return (w.Value, h.Value);
    }

    private static async Task EncodeAndWriteAsync(IStorageProvider storage, FileItem file,
        SKBitmap bmp, SKEncodedImageFormat fmt, CancellationToken ct)
        => await EncodeAndWritePathAsync(storage, AbsPath(file), bmp, fmt, 90, ct);

    private static async Task EncodeAndWritePathAsync(IStorageProvider storage, string path,
        SKBitmap bmp, SKEncodedImageFormat fmt, int quality, CancellationToken ct)
    {
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(fmt, quality);
        await using var s = await storage.OpenWriteAsync(path, ct);
        data.SaveTo(s);
        await s.FlushAsync(ct);
    }

    /// <summary>Recarrega tamanho/datas/dimensões e regenera thumbnail após escrita in-place.</summary>
    private async Task RefreshCatalogAsync(CatalogContext ctx, IStorageProvider storage,
        FileItem file, CancellationToken ct)
    {
        var path = AbsPath(file);
        var info = await storage.GetInfoAsync(path, ct);
        if (info is not null)
        {
            file.Size = info.Size;
            file.ModifiedUtc = info.ModifiedUtc;
        }
        await using var s = await storage.OpenReadAsync(path, ct);
        ctx.Thumbnails.RemoveRange(ctx.Thumbnails.Where(t => t.FileItemId == file.Id));
        await ctx.SaveChangesAsync(ct);
        file.Thumbnail = null;
        await new ThumbnailService().GenerateAsync(ctx, file, s, ct);
        await ctx.SaveChangesAsync(ct);
    }

    /// <summary>Registra no catálogo um novo arquivo gerado (conversão/resize).</summary>
    private async Task<FileItem?> RegisterConvertedAsync(CatalogContext ctx,
        IStorageProvider storage, FileItem source, string newPath, string newName,
        CancellationToken ct)
    {
        var info = await storage.GetInfoAsync(newPath, ct);
        if (info is null) return null;

        var existing = await ctx.Files
            .FirstOrDefaultAsync(f => f.FolderId == source.FolderId && f.Name == newName, ct);
        var item = existing ?? new FileItem { FolderId = source.FolderId, Name = newName };
        item.Extension = Path.GetExtension(newName).TrimStart('.').ToLowerInvariant();
        item.Kind = FileKindClassifier.Classify(newName);
        item.Size = info.Size;
        item.CreatedUtc = info.CreatedUtc;
        item.ModifiedUtc = info.ModifiedUtc;
        if (existing is null) ctx.Files.Add(item);
        await ctx.SaveChangesAsync(ct);

        await using var s = await storage.OpenReadAsync(newPath, ct);
        if (item.Thumbnail is not null)
            ctx.Thumbnails.Remove(item.Thumbnail);
        item.Thumbnail = null;
        await new ThumbnailService().GenerateAsync(ctx, item, s, ct);
        await ctx.SaveChangesAsync(ct);
        return item;
    }
}
