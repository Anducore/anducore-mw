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
            using var rotated = BitmapOps.Rotate(bmp, degrees);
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
            using var scaled = BitmapOps.Resize(bmp, width, height);
            if (scaled is null) return null;
            var (w, h) = (scaled.Width, scaled.Height);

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
            BitmapOps.Watermark(bmp, text, opacity);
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
            using var cropped = BitmapOps.Crop(bmp, x, y, w, h);
            if (cropped is null) return true; // nada a cortar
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
            if (!BitmapOps.ApplyFilter(bmp, filter)) return false;
            await EncodeAndWriteAsync(storage, file, bmp, FormatFor(file.Extension), ct);
        }
        await RefreshCatalogAsync(ctx, storage, file, ct);
        return true;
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

    public static async Task<SKBitmap?> DecodeAsync(IStorageProvider storage, FileItem file,
        CancellationToken ct)
    {
        try
        {
            await using var s = await storage.OpenReadAsync(AbsPath(file), ct);
            return BitmapOps.Decode(s);
        }
        catch { return null; }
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
