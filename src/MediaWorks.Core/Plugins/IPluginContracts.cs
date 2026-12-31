using MediaWorks.Core.Entities;
using MediaWorks.Core.Storage;

namespace MediaWorks.Core.Plugins;

/// <summary>
/// Ponto de entrada de um plugin MediaWorks. Um assembly pode conter vários
/// tipos implementando esta interface — todos são instanciados e inicializados.
/// Plugins ficam em &lt;DataDir&gt;/plugins/**.dll ou &lt;app&gt;/plugins/**.dll.
/// </summary>
public interface IMediaWorksPlugin
{
    /// <summary>Identificador único estável (ex.: "minhaempresa.mw.heic").</summary>
    string Id { get; }
    string Name { get; }
    string Version { get; }

    /// <summary>Chamado uma vez na inicialização do app para registrar extensões.</summary>
    void Initialize(IPluginHost host);
}

/// <summary>Serviços que o app oferece aos plugins durante a inicialização.</summary>
public interface IPluginHost
{
    /// <summary>Pasta de dados privada do plugin (&lt;DataDir&gt;/plugins-data/&lt;id&gt;).</summary>
    string PluginDataDir { get; }

    /// <summary>Registra um renderer de thumbnail para formatos extras.</summary>
    void RegisterThumbnailRenderer(IPluginThumbnailRenderer renderer);

    /// <summary>Registra um passo de batch executável via BatchEngine.</summary>
    void RegisterBatchStep(IPluginBatchStep step);

    /// <summary>Log de diagnóstico do plugin (vai para logs/plugins.log).</summary>
    void Log(string message);
}

/// <summary>
/// Renderer de thumbnail fornecido por plugin. Recebe o conteúdo do arquivo e
/// devolve uma imagem codificada (png/jpeg/webp) já limitada a maxSide — sem
/// depender de SkiaSharp no plugin.
/// </summary>
public interface IPluginThumbnailRenderer
{
    /// <summary>True se este renderer cobre a extensão/kind informados.</summary>
    bool CanHandle(string extension, FileKind kind);

    /// <summary>Bytes de imagem codificada (png/jpeg/webp) ou null em falha.</summary>
    Task<byte[]?> RenderAsync(Stream source, int maxSide, CancellationToken ct = default);
}

/// <summary>Passo de batch fornecido por plugin (Op é o nome usado no set).</summary>
public interface IPluginBatchStep
{
    /// <summary>Nome da operação (ex.: "posterize"). Não pode colidir com ops nativas.</summary>
    string Op { get; }

    /// <summary>Descrição curta exibida na UI de composição de batch.</summary>
    string Description { get; }

    /// <summary>Executa o passo; false = falha suave (não aborta os próximos passos).</summary>
    Task<bool> ExecuteAsync(IPluginBatchContext ctx, string? argA, string? argB,
        CancellationToken ct = default);
}

/// <summary>Contexto de execução de um passo de batch de plugin.</summary>
public interface IPluginBatchContext
{
    /// <summary>Entidade do catálogo (pode gravar metadados — o engine salva).</summary>
    FileItem File { get; }

    /// <summary>Storage do volume do arquivo (local ou remoto).</summary>
    IStorageProvider Storage { get; }

    /// <summary>Caminho absoluto do arquivo dentro do provider.</summary>
    string AbsolutePath { get; }

    Task<Stream> OpenReadAsync(CancellationToken ct = default);
    Task<Stream> OpenWriteAsync(CancellationToken ct = default);
}
