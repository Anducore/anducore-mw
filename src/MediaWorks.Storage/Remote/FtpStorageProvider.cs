using FluentFTP;
using MediaWorks.Core.Storage;

namespace MediaWorks.Storage.Remote;

/// <summary>Provider VFS para volumes FTP/FTPS.</summary>
public class FtpStorageProvider : IStorageProvider, IAsyncDisposable
{
    private readonly AsyncFtpClient _client;

    private FtpStorageProvider(AsyncFtpClient client) => _client = client;

    /// <summary>Normaliza separador para o servidor (POSIX '/').</summary>
    private static string Norm(string path) => path.Replace('\\', '/');

    public string Scheme => "ftp";
    public bool CanWrite => true;

    /// <summary>Conecta e autentica; retorna null em falha.</summary>
    public static async Task<FtpStorageProvider?> ConnectAsync(
        string host, int port, string user, string password,
        bool useSsl, CancellationToken ct = default)
    {
        try
        {
            var client = new AsyncFtpClient(host, user, password, port);
            if (useSsl)
            {
                client.Config.EncryptionMode = FtpEncryptionMode.Auto;
                client.Config.ValidateAnyCertificate = true;
            }
            await client.Connect(ct);
            return new FtpStorageProvider(client);
        }
        catch { return null; }
    }

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            if (!_client.IsConnected) await _client.Connect(ct);
            return _client.IsConnected;
        }
        catch { return false; }
    }

    public async Task<StorageEntry?> GetInfoAsync(string path, CancellationToken ct = default)
    {
        path = Norm(path);
        try
        {
            var i = await _client.GetObjectInfo(path, false, ct);
            if (i is null) return null;
            return new StorageEntry(path, i.Name,
                i.Type == FtpObjectType.Directory
                    ? StorageEntryKind.Directory : StorageEntryKind.File,
                i.Size, i.Modified.ToUniversalTime(), i.Created.ToUniversalTime());
        }
        catch { return null; }
    }

    public async IAsyncEnumerable<StorageEntry> EnumerateAsync(
        string directoryPath,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var items = await _client.GetListing(Norm(directoryPath), ct);
        foreach (var i in items)
            yield return new StorageEntry(i.FullName, i.Name,
                i.Type == FtpObjectType.Directory
                    ? StorageEntryKind.Directory : StorageEntryKind.File,
                i.Size, i.Modified.ToUniversalTime(), i.Created.ToUniversalTime());
    }

    public async Task<Stream> OpenReadAsync(string path, CancellationToken ct = default)
        => await _client.OpenRead(Norm(path), token: ct);

    public async Task<Stream> OpenWriteAsync(string path, CancellationToken ct = default)
        => await _client.OpenWrite(Norm(path), token: ct);

    public async Task CreateDirectoryAsync(string path, CancellationToken ct = default)
        => await _client.CreateDirectory(Norm(path), true, ct);

    public async Task MoveAsync(string sourcePath, string destPath, CancellationToken ct = default)
    {
        if (await _client.DirectoryExists(Norm(sourcePath), ct))
            await _client.MoveDirectory(Norm(sourcePath), Norm(destPath), FtpRemoteExists.Overwrite, ct);
        else
            await _client.MoveFile(Norm(sourcePath), Norm(destPath), FtpRemoteExists.Overwrite, ct);
    }

    /// <summary>FTP não tem cópia remota — baixa e sobe em buffer.</summary>
    public async Task CopyAsync(string sourcePath, string destPath, CancellationToken ct = default)
    {
        await using var src = await OpenReadAsync(sourcePath, ct);
        await using var dst = await OpenWriteAsync(destPath, ct);
        await src.CopyToAsync(dst, ct);
    }

    public async Task DeleteAsync(string path, CancellationToken ct = default)
    {
        if (await _client.DirectoryExists(Norm(path), ct))
            await _client.DeleteDirectory(Norm(path), ct);
        else
            await _client.DeleteFile(Norm(path), ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_client.IsConnected) await _client.Disconnect();
        _client.Dispose();
    }
}
