using MediaWorks.Core.Entities;
using MediaWorks.Core.Plugins;
using MediaWorks.Core.Storage;
using MediaWorks.Services.Editing;

namespace MediaWorks.Services.Plugins;

/// <summary>Contexto de execução passado a passos de batch de plugin.</summary>
public sealed class PluginBatchContext : IPluginBatchContext
{
    public PluginBatchContext(FileItem file, IStorageProvider storage)
    {
        File = file;
        Storage = storage;
    }

    public FileItem File { get; }
    public IStorageProvider Storage { get; }
    public string AbsolutePath => ImageEditService.AbsPath(File);

    public Task<Stream> OpenReadAsync(CancellationToken ct = default)
        => Storage.OpenReadAsync(AbsolutePath, ct);

    public Task<Stream> OpenWriteAsync(CancellationToken ct = default)
        => Storage.OpenWriteAsync(AbsolutePath, ct);
}
