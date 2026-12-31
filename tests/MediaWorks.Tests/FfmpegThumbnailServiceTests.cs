using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services.Thumbnails;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

public class FfmpegThumbnailServiceTests
{
    public FfmpegThumbnailServiceTests()
    {
        FfmpegThumbnailService.FfmpegPath = null;
        FfmpegThumbnailService.ResetCache();
    }

    [Fact]
    public void Resolve_ConfiguradoInexistente_CaiNaPath()
    {
        FfmpegThumbnailService.FfmpegPath = @"C:\nao\existe\ffmpeg.exe";
        FfmpegThumbnailService.ResetCache();
        // sem ffmpeg na máquina → null; se houver, retorna caminho válido
        var r = FfmpegThumbnailService.Resolve();
        Assert.True(r is null || File.Exists(r));
    }

    [Fact]
    public async Task TryGenerate_SemFfmpeg_RetornaNull()
    {
        if (FfmpegThumbnailService.Resolve() is not null)
            return; // ffmpeg instalado — comportamento coberto por E2E manual

        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"ff_{Guid.NewGuid():N}").Options;
        await using var ctx = new CatalogContext(options);
        var file = new FileItem
        {
            Name = "v.mp4", Extension = "mp4", Kind = FileKind.Video,
            Folder = new CatalogFolder { Name = "r", RelativePath = "" }
        };
        var thumb = await FfmpegThumbnailService.TryGenerateAsync(
            ctx, file, @"C:\inexistente\v.mp4", default);
        Assert.Null(thumb);
    }

    [Fact]
    public async Task TryGenerate_IgnoraTiposNaoAv()
    {
        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"ff_{Guid.NewGuid():N}").Options;
        await using var ctx = new CatalogContext(options);
        var file = new FileItem
        {
            Name = "f.png", Extension = "png", Kind = FileKind.Image,
            Folder = new CatalogFolder { Name = "r", RelativePath = "" }
        };
        var thumb = await FfmpegThumbnailService.TryGenerateAsync(
            ctx, file, "qualquer.png", default);
        Assert.Null(thumb);
    }
}
