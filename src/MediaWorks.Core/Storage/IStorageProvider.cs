namespace MediaWorks.Core.Storage;

public enum StorageEntryKind
{
    File = 0,
    Directory
}

/// <summary>Entrada retornada por um provider de storage (VFS).</summary>
public sealed record StorageEntry(
    string Path,
    string Name,
    StorageEntryKind Kind,
    long Size,
    DateTime ModifiedUtc,
    DateTime CreatedUtc);

/// <summary>
/// Abstração de storage (VFS): filesystem local, FTP/SFTP, nuvem etc.
/// Toda navegação/catalogação do app passa por esta interface — arquivos remotos
/// são tratados como volumes normais.
/// </summary>
public interface IStorageProvider
{
    /// <summary>Esquema identificador do provider (local, ftp, sftp, onedrive, ...).</summary>
    string Scheme { get; }

    /// <summary>Testa se o endpoint/volume está acessível.</summary>
    Task<bool> IsAvailableAsync(CancellationToken ct = default);

    /// <summary>Informações de uma entrada (arquivo ou diretório).</summary>
    Task<StorageEntry?> GetInfoAsync(string path, CancellationToken ct = default);

    /// <summary>Lista entradas diretas de um diretório.</summary>
    IAsyncEnumerable<StorageEntry> EnumerateAsync(string directoryPath, CancellationToken ct = default);

    /// <summary>Abre stream de leitura de um arquivo.</summary>
    Task<Stream> OpenReadAsync(string path, CancellationToken ct = default);

    /// <summary>Abre stream de escrita (cria/trunca o arquivo).</summary>
    Task<Stream> OpenWriteAsync(string path, CancellationToken ct = default)
        => throw new NotSupportedException($"{Scheme}: escrita não suportada");

    /// <summary>Cria um diretório (e pais, se necessário).</summary>
    Task CreateDirectoryAsync(string path, CancellationToken ct = default)
        => throw new NotSupportedException($"{Scheme}: escrita não suportada");

    /// <summary>Renomeia/move um arquivo ou diretório.</summary>
    Task MoveAsync(string sourcePath, string destPath, CancellationToken ct = default)
        => throw new NotSupportedException($"{Scheme}: escrita não suportada");

    /// <summary>Copia um arquivo.</summary>
    Task CopyAsync(string sourcePath, string destPath, CancellationToken ct = default)
        => throw new NotSupportedException($"{Scheme}: escrita não suportada");

    /// <summary>Exclui um arquivo ou diretório.</summary>
    Task DeleteAsync(string path, CancellationToken ct = default)
        => throw new NotSupportedException($"{Scheme}: escrita não suportada");

    /// <summary>Indica se o provider suporta escrita.</summary>
    bool CanWrite => false;
}
