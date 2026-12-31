using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using MediaWorks.Services.Editing;
using MediaWorks.Services.Plugins;
using MediaWorks.Storage.Local;
using MediaWorks.Services.Thumbnails;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace MediaWorks.Tests;

public class PluginLoaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), $"mw_plugin_{Guid.NewGuid():N}");
    private readonly string _pluginDir;

    public PluginLoaderTests()
    {
        PluginRegistry.Reset();
        Directory.CreateDirectory(_dir);
        _pluginDir = Path.Combine(_dir, "plugins");
        Directory.CreateDirectory(_pluginDir);
        // o projeto de teste referencia MediaWorks.TestPlugin — a DLL está no bin
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "MediaWorks.TestPlugin.dll"),
            Path.Combine(_pluginDir, "MediaWorks.TestPlugin.dll"));
    }

    public void Dispose()
    {
        PluginRegistry.Reset();
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void LoadAll_CarregaPluginERegistraExtensoes()
    {
        var logs = new List<string>();
        var count = new PluginLoader(_dir, logs.Add).LoadAll();

        Assert.Equal(1, count);
        var p = Assert.Single(PluginRegistry.Plugins);
        Assert.Equal("mw.test.sample", p.Id);
        Assert.NotNull(PluginRegistry.FindStep("mark"));
        Assert.NotNull(PluginRegistry.FindRenderer("mwtest", FileKind.Image));
        Assert.Null(PluginRegistry.FindRenderer("jpg", FileKind.Image));
    }

    [Fact]
    public void LoadAll_DiretorioInexistente_NaoFalha()
        => Assert.Equal(0, new PluginLoader(
            Path.Combine(_dir, "vazio")).LoadAll());

    [Fact]
    public void PassoReservado_NaoRegistra()
    {
        Assert.False(PluginRegistry.AddStep(new FakeNativeStep()));
    }

    [Fact]
    public async Task BatchEngine_ExecutaPassoDePlugin()
    {
        new PluginLoader(_dir).LoadAll();

        var mediaDir = Path.Combine(_dir, "media");
        Directory.CreateDirectory(mediaDir);
        await File.WriteAllBytesAsync(Path.Combine(mediaDir, "foto.png"), [1, 2, 3]);

        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"plug_{Guid.NewGuid():N}").Options;
        var catalog = new CatalogService(options);
        var file = new FileItem
        {
            Folder = new CatalogFolder
            {
                Volume = new CatalogVolume
                {
                    Kind = VolumeKind.Local, Label = "t",
                    RootPath = mediaDir, SerialOrEndpoint = mediaDir
                },
                Name = "root", RelativePath = ""
            },
            Name = "foto.png", Extension = "png", Kind = FileKind.Image
        };

        await using var ctx = new CatalogContext(options);
        var engine = new BatchEngine(catalog);
        var ok = await engine.RunAsync(ctx, new LocalStorageProvider(), [file],
            [new BatchStep("mark", "batata")], _ => null);

        Assert.Equal(1, ok);
        var markPath = Path.Combine(mediaDir, "foto.mark");
        Assert.True(File.Exists(markPath));
        Assert.Equal("batata", await File.ReadAllTextAsync(markPath));
    }

    [Fact]
    public async Task ThumbnailService_UsaRendererDePlugin()
    {
        new PluginLoader(_dir).LoadAll();

        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"plug_{Guid.NewGuid():N}").Options;
        var file = new FileItem
        {
            Name = "x.mwtest", Extension = "mwtest", Kind = FileKind.Image,
            Folder = new CatalogFolder { Name = "r", RelativePath = "",
                Volume = new CatalogVolume { Kind = VolumeKind.Local,
                    RootPath = _dir, SerialOrEndpoint = _dir } }
        };

        await using var ctx = new CatalogContext(options);
        // conteúdo indecodável pelos built-ins — só o plugin resolve
        var thumb = await new ThumbnailService().GenerateAsync(
            ctx, file, new MemoryStream([0xDE, 0xAD, 0xBE, 0xEF]));

        Assert.NotNull(thumb);
        Assert.Equal("image/jpeg", thumb!.MimeType);
        Assert.True(thumb.Data.Length > 0);
    }

    private sealed class FakeNativeStep : MediaWorks.Core.Plugins.IPluginBatchStep
    {
        public string Op => "rotate"; // reservado — nativo
        public string Description => "fake";
        public Task<bool> ExecuteAsync(MediaWorks.Core.Plugins.IPluginBatchContext ctx,
            string? argA, string? argB, CancellationToken ct = default)
            => Task.FromResult(true);
    }
}
