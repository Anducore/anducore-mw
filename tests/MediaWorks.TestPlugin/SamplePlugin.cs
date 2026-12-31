using MediaWorks.Core.Entities;
using MediaWorks.Core.Plugins;

namespace MediaWorks.TestPlugin;

/// <summary>Plugin de teste: renderer para ".mwtest" + passo de batch "mark".</summary>
public sealed class SamplePlugin : IMediaWorksPlugin
{
    public string Id => "mw.test.sample";
    public string Name => "Sample Test Plugin";
    public string Version => "1.0.0";

    public void Initialize(IPluginHost host)
    {
        host.RegisterThumbnailRenderer(new TestRenderer());
        host.RegisterBatchStep(new MarkStep());
        host.Log("sample plugin initialized");
    }
}

public sealed class TestRenderer : IPluginThumbnailRenderer
{
    // PNG 1x1 vermelho
    private static readonly byte[] Pixel = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    public bool CanHandle(string extension, FileKind kind)
        => extension == "mwtest";

    public Task<byte[]?> RenderAsync(Stream source, int maxSide,
        CancellationToken ct = default)
        => Task.FromResult<byte[]?>(Pixel);
}

public sealed class MarkStep : IPluginBatchStep
{
    public string Op => "mark";
    public string Description => "grava <nome>.mark ao lado do arquivo";

    public async Task<bool> ExecuteAsync(IPluginBatchContext ctx,
        string? argA, string? argB, CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(ctx.AbsolutePath)!;
        var mark = Path.Combine(dir,
            Path.GetFileNameWithoutExtension(ctx.AbsolutePath) + ".mark");
        await using var s = await ctx.Storage.OpenWriteAsync(mark, ct);
        var bytes = System.Text.Encoding.UTF8.GetBytes(argA ?? "marked");
        await s.WriteAsync(bytes, ct);
        await s.FlushAsync(ct);
        return true;
    }
}
