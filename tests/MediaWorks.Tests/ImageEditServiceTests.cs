using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services.Editing;
using MediaWorks.Storage.Local;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace MediaWorks.Tests;

public class ImageEditServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"mw_edit_{Guid.NewGuid():N}");
    private readonly DbContextOptions<CatalogContext> _options;
    private readonly LocalStorageProvider _storage = new();
    private readonly ImageEditService _svc = new();

    public ImageEditServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"edit_{Guid.NewGuid():N}").Options;
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    /// <summary>Cria PNG real no disco e registro equivalente no catálogo.</summary>
    private async Task<FileItem> SeedAsync(string name = "foto.png", int w = 40, int h = 20)
    {
        using var bmp = new SKBitmap(w, h);
        using (var canvas = new SKCanvas(bmp)) canvas.Clear(SKColors.SteelBlue);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 90);
        await File.WriteAllBytesAsync(Path.Combine(_dir, name), data.ToArray());

        await using var ctx = new CatalogContext(_options);
        var file = new FileItem
        {
            Folder = new CatalogFolder
            {
                Volume = new CatalogVolume
                {
                    Kind = VolumeKind.Local, Label = "tmp",
                    RootPath = _dir, SerialOrEndpoint = _dir
                },
                Name = "root", RelativePath = ""
            },
            Name = name, Extension = "png", Kind = FileKind.Image, Size = data.Size
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();
        return file;
    }

    private CatalogContext Ctx() => new(_options);

    [Fact]
    public async Task Rotate90TrocaDimensoesERegeneraThumb()
    {
        var file = await SeedAsync();
        await using var ctx = Ctx();

        Assert.True(await _svc.RotateAsync(ctx, _storage, file, 90));
        Assert.Equal(20, file.Width);
        Assert.Equal(40, file.Height);
        Assert.NotNull(file.Thumbnail);

        var reloaded = SKBitmap.Decode(Path.Combine(_dir, "foto.png"));
        Assert.Equal(20, reloaded.Width);
        Assert.Equal(40, reloaded.Height);
    }

    [Fact]
    public async Task ConvertGeraNovoArquivoCatalogado()
    {
        var file = await SeedAsync();
        await using var ctx = Ctx();

        var novo = await _svc.ConvertAsync(ctx, _storage, file, "jpg");
        Assert.NotNull(novo);
        Assert.True(File.Exists(Path.Combine(_dir, "foto.jpg")));
        Assert.Equal("jpg", novo!.Extension);
        Assert.NotNull(novo.Thumbnail);

        Assert.Equal(2, await ctx.Files.CountAsync());
    }

    [Fact]
    public async Task ResizeMantemProporcaoComUmLado()
    {
        var file = await SeedAsync(); // 40×20
        await using var ctx = Ctx();

        var novo = await _svc.ResizeCopyAsync(ctx, _storage, file, 20, null);
        Assert.NotNull(novo);
        Assert.Equal(20, novo!.Width);
        Assert.Equal(10, novo.Height);
        Assert.True(File.Exists(Path.Combine(_dir, "foto_20x10.png")));
    }

    [Fact]
    public async Task WatermarkEscreveNoArquivoEAtualizaThumb()
    {
        var file = await SeedAsync();
        await using var ctx = Ctx();

        Assert.True(await _svc.WatermarkAsync(ctx, _storage, file, "© Teste", 0.6f));
        Assert.NotNull(file.Thumbnail);
        var bytes = await File.ReadAllBytesAsync(Path.Combine(_dir, "foto.png"));
        Assert.NotNull(SKBitmap.Decode(bytes));
    }

    [Fact]
    public async Task CropReduzDimensoesEAtualizaCatalogo()
    {
        var file = await SeedAsync(); // 40x20
        await using var ctx = Ctx();

        Assert.True(await _svc.CropAsync(ctx, _storage, file, 10, 5, 20, 10));
        Assert.Equal(20, file.Width);
        Assert.Equal(10, file.Height);
        Assert.NotNull(file.Thumbnail);

        var reloaded = SKBitmap.Decode(Path.Combine(_dir, "foto.png"));
        Assert.Equal(20, reloaded.Width);
        Assert.Equal(10, reloaded.Height);
    }

    [Fact]
    public async Task CropForaDosLimitesEhClampado()
    {
        var file = await SeedAsync(); // 40x20
        await using var ctx = Ctx();

        // retângulo estoura a imagem — deve clampar, não falhar
        Assert.True(await _svc.CropAsync(ctx, _storage, file, 30, 10, 100, 100));
        var reloaded = SKBitmap.Decode(Path.Combine(_dir, "foto.png"));
        Assert.Equal(10, reloaded.Width);
        Assert.Equal(10, reloaded.Height);
    }

    [Fact]
    public async Task Filter_GrayscaleNaoAlteraDimensoes()
    {
        var file = await SeedAsync(); // 40x20
        await using var ctx = Ctx();

        Assert.True(await _svc.ApplyFilterAsync(ctx, _storage, file, "grayscale"));
        var reloaded = SKBitmap.Decode(Path.Combine(_dir, "foto.png"));
        Assert.Equal(40, reloaded.Width);
        Assert.Equal(20, reloaded.Height);
        Assert.NotNull(file.Thumbnail);
    }

    [Fact]
    public async Task Filter_DesconhecidoRetornaFalse()
    {
        var file = await SeedAsync();
        await using var ctx = Ctx();
        Assert.False(await _svc.ApplyFilterAsync(ctx, _storage, file, "neon"));
    }

    [Theory]
    [InlineData("autolevels")]
    [InlineData("sharpen")]
    [InlineData("blur")]
    [InlineData("brighten")]
    [InlineData("darken")]
    [InlineData("contrastup")]
    [InlineData("contrastdown")]
    public async Task Filter_NovosFiltrosPreservamDimensoes(string filter)
    {
        var file = await SeedAsync(); // 40x20
        await using var ctx = Ctx();

        Assert.True(await _svc.ApplyFilterAsync(ctx, _storage, file, filter));
        var reloaded = SKBitmap.Decode(Path.Combine(_dir, "foto.png"));
        Assert.Equal(40, reloaded.Width);
        Assert.Equal(20, reloaded.Height);
    }

    [Fact]
    public async Task Filter_AutoLevelsExpandeContraste()
    {
        var file = await SeedAsync();
        await using var ctx = Ctx();

        // imagem de faixa estreita: metade 100, metade 140
        using (var bmp = new SKBitmap(40, 20))
        {
            using (var canvas = new SKCanvas(bmp))
            {
                canvas.Clear(new SKColor(100, 100, 100));
                canvas.DrawRect(20, 0, 20, 20,
                    new SKPaint { Color = new SKColor(140, 140, 140) });
            }
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 90);
            await File.WriteAllBytesAsync(Path.Combine(_dir, "foto.png"), data.ToArray());
        }

        Assert.True(await _svc.ApplyFilterAsync(ctx, _storage, file, "autolevels"));
        var depois = SKBitmap.Decode(Path.Combine(_dir, "foto.png")).Pixels;
        Assert.Equal(0, depois.Min(p => p.Red));
        Assert.Equal(255, depois.Max(p => p.Red));
    }
}
