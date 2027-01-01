using System.IO.Compression;
using MediaWorks.Core;

namespace MediaWorks.Services.Thumbnails;

/// <summary>
/// Download e instalação opt-in do FFmpeg: baixa o build "essentials" oficial
/// (gyan.dev, listado em ffmpeg.org) e extrai apenas bin/ffmpeg.exe para
/// &lt;DataDir&gt;/ffmpeg/ffmpeg.exe — sem mexer no PATH nem exigir admin.
/// </summary>
public static class FfmpegInstaller
{
    /// <summary>Build "essentials" estável do FFmpeg para Windows x64 (~90 MB).</summary>
    public const string DownloadUrl =
        "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";

    /// <summary>Destino da instalação gerenciada pelo app.</summary>
    public static string TargetPath
        => Path.Combine(AppPaths.DataDir, "ffmpeg", "ffmpeg.exe");

    /// <summary>
    /// Baixa e instala o ffmpeg.exe; retorna o caminho instalado.
    /// progress: (bytes recebidos, total) — total pode ser null.
    /// </summary>
    public static async Task<string> InstallAsync(
        IProgress<(long Received, long? Total)>? progress = null,
        CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(TargetPath)!;
        Directory.CreateDirectory(dir);
        var zipPath = Path.Combine(Path.GetTempPath(), $"ffmpeg-{Guid.NewGuid():N}.zip");
        try
        {
            using (var http = new HttpClient())
            {
                http.Timeout = TimeSpan.FromMinutes(15);
                using var resp = await http.GetAsync(DownloadUrl,
                    HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();
                var total = resp.Content.Headers.ContentLength;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(zipPath);
                var buf = new byte[256 * 1024];
                long received = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    received += n;
                    progress?.Report((received, total));
                }
            }

            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var entry = zip.Entries.FirstOrDefault(e =>
                    e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase));
                if (entry is null)
                    throw new InvalidDataException("ffmpeg.exe não encontrado no pacote.");
                await using var es = entry.Open();
                await using var fs = File.Create(TargetPath);
                await es.CopyToAsync(fs, ct);
            }
            return TargetPath;
        }
        finally
        {
            try { File.Delete(zipPath); } catch { }
        }
    }
}
