namespace MediaWorks.Core.AI;

/// <summary>
/// Provedor de IA plugável — OPT-IN: nenhum provider vem ativado por padrão.
/// Implementações previstas: ONNX local (privacidade) e APIs externas.
/// </summary>
public interface IAiProvider
{
    /// <summary>Nome exibido nas configurações.</summary>
    string Name { get; }

    /// <summary>Provider está configurado e respondendo?</summary>
    Task<bool> IsAvailableAsync(CancellationToken ct = default);

    /// <summary>Sugere keywords/tags para uma imagem (bytes do arquivo).</summary>
    Task<IReadOnlyList<string>> SuggestTagsAsync(
        byte[] imageBytes, int maxTags = 10, CancellationToken ct = default);

    /// <summary>Embedding da imagem para busca semântica por conteúdo.</summary>
    Task<float[]?> EmbedImageAsync(byte[] imageBytes, CancellationToken ct = default);

    /// <summary>Embedding de texto para busca "imagem por descrição".</summary>
    Task<float[]?> EmbedTextAsync(string text, CancellationToken ct = default);

    /// <summary>Score 0..1 de conteúdo adulto/sensível (NSFW) — para filtragem.</summary>
    Task<double> NsfwScoreAsync(byte[] imageBytes, CancellationToken ct = default);

    /// <summary>Detecta rostos na imagem (caixas normalizadas 0–1). Default: sem suporte.</summary>
    Task<IReadOnlyList<FaceBox>> DetectFacesAsync(
        byte[] imageBytes, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<FaceBox>>([]);
}

/// <summary>Provider nulo (padrão): IA desligada, tudo no-op.</summary>
public sealed class NullAiProvider : IAiProvider
{
    public string Name => "Nenhum (IA desativada)";
    public Task<bool> IsAvailableAsync(CancellationToken ct = default)
        => Task.FromResult(false);
    public Task<IReadOnlyList<string>> SuggestTagsAsync(
        byte[] imageBytes, int maxTags = 10, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<string>>([]);
    public Task<float[]?> EmbedImageAsync(byte[] imageBytes, CancellationToken ct = default)
        => Task.FromResult<float[]?>(null);
    public Task<float[]?> EmbedTextAsync(string text, CancellationToken ct = default)
        => Task.FromResult<float[]?>(null);
    public Task<double> NsfwScoreAsync(byte[] imageBytes, CancellationToken ct = default)
        => Task.FromResult(0.0);
}
