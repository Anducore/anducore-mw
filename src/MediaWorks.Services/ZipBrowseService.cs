using System.IO.Compression;
using MediaWorks.Core.Catalog;
using MediaWorks.Core.Entities;
using MediaWorks.Services.Thumbnails;

namespace MediaWorks.Services;

/// <summary>
/// Navega um .zip como "pasta": lista entradas de imagem e gera thumbnails
/// on-the-fly (sem catalogar — FileItems fabricados em memória).
/// </summary>
public static class ZipBrowseService
{
    /// <summary>Retorna FileItems de memória para entradas de imagem do zip.</summary>
    public static List<FileItem> ReadEntries(string zipPath, CancellationToken ct = default)
    {
        var items = new List<FileItem>();
        using var archive = ZipFile.OpenRead(zipPath);
        var seq = 0L;
        foreach (var e in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (e.Length == 0 || e.FullName.EndsWith('/')) continue;
            var kind = FileKindClassifier.Classify(e.Name);
            if (kind != FileKind.Image) continue;
            var item = new FileItem
            {
                Id = --seq, // ids negativos = não catalogados
                Name = $"{zipPath}::{e.FullName}",
                Extension = Path.GetExtension(e.Name).TrimStart('.').ToLowerInvariant(),
                Kind = kind,
                Size = e.Length,
                ModifiedUtc = e.LastWriteTime.UtcDateTime
            };
            try
            {
                using var s = e.Open();
                var data = ThumbnailService.DecodeThumbData(s);
                if (data is not null)
                    item.Thumbnail = new Thumbnail { Data = data, MimeType = "image/jpeg" };
            }
            catch { /* entrada corrompida — sem thumb */ }
            items.Add(item);
        }
        return items;
    }

    /// <summary>Nome de exibição (sem o prefixo zip::).</summary>
    public static string DisplayName(FileItem item)
        => item.Name.Contains("::") ? item.Name[(item.Name.IndexOf("::") + 2)..] : item.Name;
}
