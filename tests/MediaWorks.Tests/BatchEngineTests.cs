using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using MediaWorks.Services.Editing;
using MediaWorks.Storage.Local;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace MediaWorks.Tests;

public class BatchEngineTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"mw_batch_{Guid.NewGuid():N}");
    private readonly DbContextOptions<CatalogContext> _options;
    private readonly CatalogService _catalog;
    private readonly LocalStorageProvider _storage = new();
    private readonly BatchEngine _engine;

    public BatchEngineTests()
    {
        Directory.CreateDirectory(_dir);
        _options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"batch_{Guid.NewGuid():N}").Options;
        _catalog = new CatalogService(_options);
        _engine = new BatchEngine(_catalog);
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private async Task<FileItem> SeedAsync(string name = "foto.png", int w = 40, int h = 20,
        bool writeFile = true)
    {
        long size = 0;
        if (writeFile)
        {
            using var bmp = new SKBitmap(w, h);
            using (var canvas = new SKCanvas(bmp)) canvas.Clear(SKColors.SteelBlue);
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 90);
            await File.WriteAllBytesAsync(Path.Combine(_dir, name), data.ToArray());
            size = data.Size;
        }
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
            Name = name, Extension = "png", Kind = FileKind.Image, Size = size
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();
        return file;
    }

    private CatalogContext Ctx() => new(_options);

    [Fact]
    public async Task PassosDeMetadados_AplicamRatingFlagLabelKeyword()
    {
        var file = await SeedAsync(writeFile: false);
        var steps = new List<BatchStep>
        {
            new("rating", "4"),
            new("flag", "pick"),
            new("label", "red"),
            new("keyword", "viagem")
        };

        Assert.Equal(1, await _engine.RunAsync(Ctx(), _storage, [file], steps, _ => null));

        await using var ctx = Ctx();
        var f = await ctx.Files.Include(x => x.FileKeywords).ThenInclude(k => k.Keyword)
            .FirstAsync(x => x.Id == file.Id);
        Assert.Equal(4, f.Rating);
        Assert.Equal((sbyte)1, f.Flag);
        Assert.Equal("red", f.ColorLabel);
        Assert.Contains(f.FileKeywords, k => k.Keyword.Name == "viagem");
    }

    [Fact]
    public async Task SetChamaSet_ExecutaPassosAninhados()
    {
        var file = await SeedAsync(writeFile: false);
        var sets = new Dictionary<string, List<BatchStep>>
        {
            ["base"] = [new BatchStep("rating", "5")]
        };
        var steps = new List<BatchStep> { new("set", "base"), new("label", "green") };

        Assert.Equal(1, await _engine.RunAsync(Ctx(), _storage, [file], steps,
            n => sets.GetValueOrDefault(n)));

        await using var ctx = Ctx();
        var f = await ctx.Files.FirstAsync(x => x.Id == file.Id);
        Assert.Equal(5, f.Rating);
        Assert.Equal("green", f.ColorLabel);
    }

    [Fact]
    public async Task SetRecursivo_ParaNaProfundidadeMaxima()
    {
        var file = await SeedAsync(writeFile: false);
        var sets = new Dictionary<string, List<BatchStep>>
        {
            ["loop"] = [new BatchStep("set", "loop"), new BatchStep("rating", "3")]
        };

        // não pode travar — profundidade limitada
        var ok = await _engine.RunAsync(Ctx(), _storage, [file],
            [new BatchStep("set", "loop")], n => sets.GetValueOrDefault(n));
        Assert.Equal(1, ok);
    }

    [Fact]
    public async Task RotateERename_AlteraArquivoECatalogo()
    {
        var file = await SeedAsync(); // 40x20
        var steps = new List<BatchStep>
        {
            new("rotate", "90"),
            new("rename", "*_r")
        };

        Assert.Equal(1, await _engine.RunAsync(Ctx(), _storage, [file], steps, _ => null));

        Assert.False(File.Exists(Path.Combine(_dir, "foto.png")));
        Assert.True(File.Exists(Path.Combine(_dir, "foto_r.png")));
        var reloaded = SKBitmap.Decode(Path.Combine(_dir, "foto_r.png"));
        Assert.Equal(20, reloaded.Width);
        Assert.Equal(40, reloaded.Height);
    }

    [Fact]
    public async Task RenameComSequencia_UsaIndiceDoArquivo()
    {
        var a = await SeedAsync("a.png", writeFile: true);
        var b = await SeedAsync("b.png", writeFile: true);
        var steps = new List<BatchStep> { new("rename", "img_##") };

        Assert.Equal(2, await _engine.RunAsync(Ctx(), _storage, [a, b], steps, _ => null));

        Assert.True(File.Exists(Path.Combine(_dir, "img_01.png")));
        Assert.True(File.Exists(Path.Combine(_dir, "img_02.png")));
    }

    [Fact]
    public async Task ArquivoComFalha_NaoAbortaDemais()
    {
        var bom = await SeedAsync("bom.png", writeFile: true);
        var ruim = await SeedAsync("ruim.png", writeFile: false); // sem arquivo físico
        var steps = new List<BatchStep> { new("rotate", "90"), new("rating", "3") };

        // rotate falha suave (sem arquivo) — passos seguintes e demais arquivos seguem
        var ok = await _engine.RunAsync(Ctx(), _storage, [ruim, bom], steps, _ => null);
        Assert.Equal(2, ok);

        var reloaded = SKBitmap.Decode(Path.Combine(_dir, "bom.png"));
        Assert.Equal(20, reloaded.Width);
        await using var ctx = Ctx();
        Assert.Equal(3, (await ctx.Files.FirstAsync(f => f.Id == ruim.Id)).Rating);
    }

    [Fact]
    public async Task Preview_AplicaOpsDePixel_SemTocarArquivo()
    {
        var file = await SeedAsync(); // 40x20
        var steps = new List<BatchStep>
        {
            new("rotate", "90"),
            new("watermark", "demo", "0.6"),
            new("rename", "prev_##"),
            new("rating", "5")
        };

        var (bmp, notes) = await _engine.PreviewAsync(_storage, file, steps, _ => null);

        Assert.NotNull(bmp);
        Assert.Equal(20, bmp.Width);
        Assert.Equal(40, bmp.Height);
        Assert.Contains(notes, n => n.StartsWith("rename"));
        Assert.Contains(notes, n => n.StartsWith("rating"));
        bmp.Dispose();

        // arquivo original intacto (dry-run não escreve)
        var reloaded = SKBitmap.Decode(Path.Combine(_dir, "foto.png"));
        Assert.Equal(40, reloaded.Width);
        Assert.Equal(20, reloaded.Height);
        await using var ctx = Ctx();
        Assert.Equal(0, (await ctx.Files.FirstAsync(f => f.Id == file.Id)).Rating);
    }

    [Fact]
    public async Task Log_RegistraOkEFalhasPorArquivo()
    {
        var bom = await SeedAsync("bom.png", writeFile: true);
        var ruim = await SeedAsync("ruim.png", writeFile: false);
        // rename em arquivo sem físico lança exceção → FAIL no log
        var steps = new List<BatchStep> { new("rename", "r_##") };
        var log = new List<string>();

        var ok = await _engine.RunAsync(Ctx(), _storage, [bom, ruim], steps,
            _ => null, log: log);

        Assert.Equal(1, ok);
        Assert.Contains(log, l => l.StartsWith("OK    bom.png"));
        Assert.Contains(log, l => l.StartsWith("FAIL  ruim.png"));
        Assert.Equal(2, log.Count);
    }
}
