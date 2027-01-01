using System.Diagnostics;
using MediaWorks.Core.Entities;
using MediaWorks.Data;
using SkiaSharp;

namespace MediaWorks.Services.Thumbnails;

/// <summary>
/// Thumbnails de vídeo/áudio via FFmpeg quando disponível (opcional):
/// vídeo → frame JPEG em timestamp configurável; áudio → waveform PNG.
/// O binário não é distribuído — detectado em ffmpegPath (settings),
/// PATH, &lt;app&gt;/ffmpeg/ffmpeg.exe ou locais comuns.
/// </summary>
public static class FfmpegThumbnailService
{
    /// <summary>Caminho configurado para ffmpeg.exe (setting "ffmpegPath").</summary>
    public static string? FfmpegPath { get; set; }

    /// <summary>Segundo do vídeo de onde tirar o frame (setting "ffmpegSeek").</summary>
    public static int SeekSeconds { get; set; } = 10;

    private static string? _resolved; // "" = procurado e não achado

    /// <summary>Executável do FFmpeg ou null quando indisponível.</summary>
    public static string? Resolve()
    {
        if (_resolved is not null) return _resolved.Length == 0 ? null : _resolved;
        _resolved = Find() ?? "";
        return _resolved.Length == 0 ? null : _resolved;
    }

    /// <summary>Reseta o cache de detecção (testes / troca de config).</summary>
    public static void ResetCache() => _resolved = null;

    private static string? Find()
    {
        if (FfmpegPath is { Length: > 0 } cfg && File.Exists(cfg))
            return cfg;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "")
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var p = Path.Combine(dir.Trim(), "ffmpeg.exe");
            if (File.Exists(p)) return p;
        }
        foreach (var p in new[]
        {
            FfmpegInstaller.TargetPath, // instalação opt-in do próprio app
            Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe"),
            Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe"),
            @"C:\ffmpeg\bin\ffmpeg.exe",
        })
            if (File.Exists(p)) return p;
        return null;
    }

    /// <summary>
    /// Gera thumbnail via FFmpeg para vídeo (frame em SeekSeconds) ou áudio
    /// (waveform). Apenas volumes locais — remoto fica no fallback do shell.
    /// </summary>
    public static async Task<Thumbnail?> TryGenerateAsync(
        CatalogContext ctx, FileItem file, string absPath, CancellationToken ct)
    {
        if (file.Kind is not (FileKind.Video or FileKind.Audio)) return null;
        var ff = Resolve();
        if (ff is null || !File.Exists(absPath)) return null;

        var args = file.Kind == FileKind.Video
            ? $"-ss {SeekSeconds} -i \"{absPath}\" -frames:v 1 " +
              "-vf \"scale='min(256,iw)':-1\" -f image2pipe -vcodec mjpeg -"
            : $"-i \"{absPath}\" -filter_complex \"showwavespic=s=256x144\" " +
              "-frames:v 1 -f image2pipe -vcodec png -";

        var bytes = await RunCaptureAsync(ff, args, ct);
        if (bytes is not { Length: > 0 }) return null;
        using var bmp = SKBitmap.Decode(bytes);
        if (bmp is null) return null;
        file.Width ??= bmp.Width;
        file.Height ??= bmp.Height;
        return await ThumbnailService.EncodeThumbAsync(ctx, file, bmp);
    }

    /// <summary>Roda o ffmpeg capturando stdout (imagem codificada); timeout 20s.</summary>
    private static async Task<byte[]?> RunCaptureAsync(
        string ffmpeg, string args, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo(ffmpeg, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p is null) return null;
            using var ms = new MemoryStream();
            var stdout = p.StandardOutput.BaseStream.CopyToAsync(ms, ct);
            var stderr = p.StandardError.ReadToEndAsync(ct); // drena — evita deadlock
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                await p.WaitForExitAsync(cts.Token);
                await Task.WhenAll(stdout, stderr);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                try { p.Kill(); } catch { }
                return null; // timeout
            }
            return p.ExitCode == 0 ? ms.ToArray() : null;
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }
}
