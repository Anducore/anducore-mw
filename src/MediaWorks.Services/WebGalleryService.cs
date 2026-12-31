using System.Net;
using System.Text;
using MediaWorks.Core.Entities;

namespace MediaWorks.Services;

/// <summary>
/// Exporta arquivos para uma galeria web estática (index.html + thumbs + imagens).
/// Funciona para qualquer provider de armazenamento — lê via IStorageProvider.
/// </summary>
public sealed class WebGalleryService
{
    /// <summary>
    /// Exporta <paramref name="files"/> para <paramref name="outputDir"/>.
    /// Retorna o caminho do index.html gerado.
    /// </summary>
    public async Task<string> ExportAsync(
        IReadOnlyList<(FileItem File, byte[]? Thumb, Func<CancellationToken, Task<Stream>> OpenRead)> files,
        string outputDir, string title, CancellationToken ct = default)
    {
        var thumbsDir = Path.Combine(outputDir, "thumbs");
        var fullDir = Path.Combine(outputDir, "full");
        Directory.CreateDirectory(thumbsDir);
        Directory.CreateDirectory(fullDir);

        var cards = new StringBuilder();
        var n = 0;
        foreach (var (file, thumb, openRead) in files)
        {
            ct.ThrowIfCancellationRequested();
            n++;
            var safe = $"img{n:D4}";
            var ext = Path.GetExtension(file.Name);
            if (string.IsNullOrEmpty(ext) || ext.Length > 8) ext = ".bin";

            // copia a imagem original (se for imagem visualizável no browser)
            var isWebImage = ext is ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".avif" or ".svg" or ".bmp";
            string? fullName = null;
            if (isWebImage)
            {
                fullName = safe + ext;
                await using var src = await openRead(ct);
                await using var dst = File.Create(Path.Combine(fullDir, fullName));
                await src.CopyToAsync(dst, ct);
            }

            var hasThumb = thumb is { Length: > 0 };
            var thumbName = hasThumb ? safe + ".png" : null;
            if (hasThumb)
                await File.WriteAllBytesAsync(Path.Combine(thumbsDir, thumbName!), thumb!, ct);

            var poster = thumbName is not null
                ? $"thumbs/{thumbName}"
                : fullName is not null ? $"full/{fullName}" : null;

            var stars = file.Rating > 0
                ? new string('★', file.Rating) + new string('☆', 5 - file.Rating) : "";
            var kws = string.Join(" ", file.FileKeywords.Select(fk =>
                $"<span class=\"kw\">{WebUtility.HtmlEncode(fk.Keyword.Name)}</span>"));

            var imgTag = poster is not null
                ? $"<img src=\"{poster}\" loading=\"lazy\" alt=\"{WebUtility.HtmlEncode(file.Name)}\">"
                : "<div class=\"noimg\">📄</div>";

            var link = fullName is not null ? $"full/{fullName}" : "#";
            cards.AppendLine($"""
                <a class="card" href="{link}" target="_blank">
                  <div class="thumb">{imgTag}</div>
                  <div class="meta">
                    <span class="name" title="{WebUtility.HtmlEncode(file.Name)}">{WebUtility.HtmlEncode(file.Name)}</span>
                    <span class="stars">{stars}</span>
                    <span class="kws">{kws}</span>
                  </div>
                </a>
                """);
        }

        var html = $$"""
            <!DOCTYPE html>
            <html lang="pt-BR">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="generator" content="MediaWorks — Anducore">
            <title>{{WebUtility.HtmlEncode(title)}}</title>
            <style>
              :root{color-scheme:dark}
              body{margin:0;background:#1b1b1b;color:#ddd;font:14px/1.4 "Segoe UI",system-ui,sans-serif}
              header{position:sticky;top:0;background:#252526;border-bottom:1px solid #333;
                     padding:14px 24px;z-index:10}
              header h1{margin:0;font-size:18px;font-weight:600}
              header p{margin:4px 0 0;color:#999;font-size:12px}
              .grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(180px,1fr));
                    gap:16px;padding:24px}
              .card{background:#252526;border:1px solid #333;border-radius:8px;overflow:hidden;
                    text-decoration:none;color:inherit;transition:transform .12s,border-color .12s}
              .card:hover{transform:translateY(-2px);border-color:#0078d4}
              .thumb{aspect-ratio:1;background:#161616;display:flex;align-items:center;justify-content:center}
              .thumb img{width:100%;height:100%;object-fit:cover;display:block}
              .noimg{font-size:42px;opacity:.4}
              .meta{padding:8px 10px;display:flex;flex-direction:column;gap:2px}
              .name{font-size:12px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
              .stars{color:#f5c542;font-size:11px;min-height:14px}
              .kws{display:flex;flex-wrap:wrap;gap:4px;min-height:16px}
              .kw{background:#333;border-radius:3px;padding:0 5px;font-size:10px;color:#bbb}
              footer{padding:16px 24px;color:#666;font-size:11px;border-top:1px solid #333}
            </style>
            </head>
            <body>
            <header>
              <h1>{{WebUtility.HtmlEncode(title)}}</h1>
              <p>{{files.Count}} itens · gerado por MediaWorks em {{DateTime.Now:dd/MM/yyyy HH:mm}}</p>
            </header>
            <div class="grid">
            {{cards}}
            </div>
            <footer>MediaWorks · Anducore</footer>
            </body>
            </html>
            """;

        var indexPath = Path.Combine(outputDir, "index.html");
        await File.WriteAllTextAsync(indexPath, html, Encoding.UTF8, ct);
        return indexPath;
    }
}
