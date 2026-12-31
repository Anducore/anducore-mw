using MediaWorks.Core.AI;
using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using MediaWorks.Services.Ai;
using MediaWorks.Services.Ai.Onnx;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

public class AiTests
{
    // ---- VectorMath ----

    [Fact]
    public void CosineVetoresIguaisDaUm()
    {
        var a = new[] { 1f, 2f, 3f };
        Assert.Equal(1f, VectorMath.Cosine(a, a), 5);
    }

    [Fact]
    public void CosineOrtogonaisDaZero()
        => Assert.Equal(0f, VectorMath.Cosine([1f, 0f], [0f, 1f]), 5);

    [Fact]
    public void NormalizeL2DeixaNormaUm()
    {
        var v = VectorMath.NormalizeL2([3f, 4f]);
        Assert.Equal(1f, MathF.Sqrt(v[0] * v[0] + v[1] * v[1]), 5);
    }

    // ---- Factory ----

    [Fact]
    public void FactoryNoneRetornaNullProvider()
    {
        var p = AiProviderFactory.Create(new AiConfig("none"));
        Assert.IsType<NullAiProvider>(p);
    }

    [Fact]
    public void FactoryApiRetornaProviderExterno()
    {
        var p = AiProviderFactory.Create(
            new AiConfig("api", Endpoint: "http://x:1/v1", Model: "m"));
        Assert.IsType<ExternalApiAiProvider>(p);
        (p as IDisposable)?.Dispose();
    }

    [Fact]
    public async Task OnnxSemModeloNaoEstaDisponivel()
    {
        using var p = new OnnxAiProvider(Path.Combine(Path.GetTempPath(), "nenhum-dir"));
        Assert.False(await p.IsAvailableAsync());
    }

    // ---- ClipTokenizer (vocabulário sintético) ----

    [Fact]
    public void TokenizerAplicaMergesEPadding()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"clip_tok_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "vocab.json"), """
            {"<|startoftext|>":49406,"<|endoftext|>":49407,
             "h":10,"e":11,"l":12,"o</w>":13,"he":14,"ll":15,"llo</w>":16,"hello</w>":17}
            """);
            File.WriteAllText(Path.Combine(dir, "merges.txt"),
                "#version: 0.2\nh e\nl l\nll o</w>\nhe llo</w>\n");
            var tok = new ClipTokenizer(
                Path.Combine(dir, "vocab.json"), Path.Combine(dir, "merges.txt"));
            var ids = tok.Encode("hello");
            Assert.Equal(77, ids.Length);
            Assert.Equal(49406, ids[0]);
            Assert.Equal(17, ids[1]);   // hello</w> após todos os merges
            Assert.Equal(49407, ids[2]);
            Assert.All(ids[3..], i => Assert.Equal(0, i));
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---- AiBatchService + SemanticSearchAsync (InMemory) ----

    private sealed class FakeAiProvider : IAiProvider
    {
        public string Name => "fake";
        public Task<bool> IsAvailableAsync(CancellationToken ct = default)
            => Task.FromResult(true);
        public Task<IReadOnlyList<string>> SuggestTagsAsync(
            byte[] imageBytes, int maxTags = 10, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<string>>(["praia", "mar"]);
        public Task<float[]?> EmbedImageAsync(byte[] imageBytes, CancellationToken ct = default)
            => Task.FromResult<float[]?>([1f, 0f]);
        public Task<float[]?> EmbedTextAsync(string text, CancellationToken ct = default)
            => Task.FromResult<float[]?>([1f, 0f]);
        public Task<double> NsfwScoreAsync(byte[] imageBytes, CancellationToken ct = default)
            => Task.FromResult(0.9);
        public Task<IReadOnlyList<FaceBox>> DetectFacesAsync(
            byte[] imageBytes, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<FaceBox>>(
                [new FaceBox(0.1f, 0.2f, 0.3f, 0.4f, 0.95f)]);
    }

    private static (CatalogService svc, DbContextOptions<CatalogContext> options) NewService()
    {
        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"ai_{Guid.NewGuid():N}").Options;
        return (new CatalogService(options), options);
    }

    private static async Task<long> SeedFileAsync(
        DbContextOptions<CatalogContext> options, string name, string? embeddingJson = null)
    {
        await using var ctx = new CatalogContext(options);
        var file = new FileItem
        {
            Folder = new CatalogFolder
            {
                Volume = new CatalogVolume
                { Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s" },
                Name = "f", RelativePath = "f"
            },
            Name = name, Extension = "jpg", Kind = FileKind.Image, Size = 1,
            EmbeddingJson = embeddingJson
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();
        return file.Id;
    }

    [Fact]
    public async Task AutoTagAplicaKeywords()
    {
        var (svc, options) = NewService();
        var id = await SeedFileAsync(options, "a.jpg");
        var batch = new AiBatchService(options, new FakeAiProvider(),
            _ => Task.FromResult<byte[]?>([1, 2, 3]));

        await batch.AutoTagAsync(svc, id, CancellationToken.None);

        var files = await svc.GetFilesByKeywordAsync("praia");
        Assert.Single(files);
        Assert.Equal(id, files[0].Id);
    }

    [Fact]
    public async Task EmbedFileGravaEmbeddingJson()
    {
        var (svc, options) = NewService();
        var id = await SeedFileAsync(options, "a.jpg");
        var batch = new AiBatchService(options, new FakeAiProvider(),
            _ => Task.FromResult<byte[]?>([1, 2, 3]));

        Assert.True(await batch.EmbedFileAsync(id, CancellationToken.None));

        await using var ctx = new CatalogContext(options);
        var f = await ctx.Files.FindAsync(id);
        Assert.NotNull(f!.EmbeddingJson);
    }

    [Fact]
    public async Task NsfwScanGravaNoMetadata()
    {
        var (svc, options) = NewService();
        var id = await SeedFileAsync(options, "a.jpg");
        var batch = new AiBatchService(options, new FakeAiProvider(),
            _ => Task.FromResult<byte[]?>([1, 2, 3]));

        var score = await batch.NsfwScanAsync(id, CancellationToken.None);
        Assert.Equal(0.9, score);

        await using var ctx = new CatalogContext(options);
        var f = await ctx.Files.FindAsync(id);
        Assert.Contains("\"nsfw\"", f!.MetadataJson);
    }

    [Fact]
    public async Task DetectFacesGravaCaixasNoMetadata()
    {
        var (svc, options) = NewService();
        var id = await SeedFileAsync(options, "a.jpg");
        var batch = new AiBatchService(options, new FakeAiProvider(),
            _ => Task.FromResult<byte[]?>([1, 2, 3]));

        var n = await batch.DetectFacesAsync(id, CancellationToken.None);
        Assert.Equal(1, n);

        await using var ctx = new CatalogContext(options);
        var f = await ctx.Files.FindAsync(id);
        Assert.Contains("\"faces\"", f!.MetadataJson);
        Assert.Contains("\"facesCount\"", f.MetadataJson);
    }

    [Fact]
    public async Task SemanticSearchOrdenaPorSimilaridade()
    {
        var (svc, options) = NewService();
        var a = await SeedFileAsync(options, "a.jpg", "[1,0]");
        var b = await SeedFileAsync(options, "b.jpg", "[0,1]");
        var c = await SeedFileAsync(options, "c.jpg", "[0.9,0.1]");

        var hits = await svc.SemanticSearchAsync([1f, 0f]);

        Assert.Equal(3, hits.Count);
        Assert.Equal(a, hits[0].File.Id);
        Assert.Equal(c, hits[1].File.Id);
        Assert.Equal(b, hits[2].File.Id);
    }
}
