using MediaWorks.Core.AI;
using MediaWorks.Services.Ai.Onnx;

namespace MediaWorks.Services.Ai;

/// <summary>Configuração do provider de IA ativo (opt-in).</summary>
public sealed record AiConfig(
    /// <summary>"none" | "onnx" | "api"</summary>
    string Provider,
    /// <summary>Endpoint base da API (ex.: http://localhost:1234/v1).</summary>
    string? Endpoint = null,
    /// <summary>Chave de API já descriptografada (nunca persistir em claro).</summary>
    string? ApiKey = null,
    /// <summary>Nome do modelo na API (ex.: gpt-4o-mini, llava).</summary>
    string? Model = null,
    /// <summary>Pasta dos arquivos do modelo ONNX (image/text encoder + vocab).</summary>
    string? ModelDir = null);

/// <summary>Resolve a configuração para um provider concreto.</summary>
public static class AiProviderFactory
{
    public static IAiProvider Create(AiConfig config) => config.Provider switch
    {
        "onnx" => new OnnxAiProvider(config.ModelDir ?? ""),
        "api" => new ExternalApiAiProvider(
            config.Endpoint ?? "", config.ApiKey, config.Model),
        _ => new NullAiProvider(),
    };
}
