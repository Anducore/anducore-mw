using MediaWorks.Core.Storage;
using Renci.SshNet;
using Renci.SshNet.Sftp;

namespace MediaWorks.Storage.Remote;

/// <summary>Provider VFS para volumes SFTP (SSH).</summary>
public class SftpStorageProvider : IStorageProvider, IDisposable
{
    private readonly SftpClient _client;

    private SftpStorageProvider(SftpClient client) => _client = client;

    /// <summary>Normaliza separador para o servidor (POSIX '/').</summary>
    private static string Norm(string path) => path.Replace('\\', '/');

    public string Scheme => "sftp";
    public bool CanWrite => true;

    /// <summary>Conecta e autentica; retorna null em falha.</summary>
    public static async Task<SftpStorageProvider?> ConnectAsync(
        string host, int port, string user, string password,
        CancellationToken ct = default)
    {
        try
        {
            var client = new SftpClient(host, port, user, password);
            await Task.Run(client.Connect, ct);
            return client.IsConnected ? new SftpStorageProvider(client) : null;
        }
        catch { return null; }
    }

    public Task<bool> IsAvailableAsync(CancellationToken ct = default)
        => Task.Run(() => _client.IsConnected, ct);

    private static StorageEntry ToEntry(ISftpFile f) => new(f.FullName, f.Name,
        f.IsDirectory ? StorageEntryKind.Directory : StorageEntryKind.File,
        f.Length, f.LastWriteTimeUtc, f.LastAccessTimeUtc);

    public async Task<StorageEntry?> GetInfoAsync(string path, CancellationToken ct = default)
    {
        var f = await Task.Run(() =>
        {
            try { return _client.Get(Norm(path)); } catch { return null; }
        }, ct);
        return f is null ? null : ToEntry(f);
    }

    public async IAsyncEnumerable<StorageEntry> EnumerateAsync(
        string directoryPath,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var items = await Task.Run(() => _client.ListDirectory(Norm(directoryPath)).ToArray(), ct);
        foreach (var f in items)
            if (f.Name is not ("." or ".."))
                yield return ToEntry(f);
    }

    public async Task<Stream> OpenReadAsync(string path, CancellationToken ct = default)
        => await Task.Run(() => (Stream)_client.OpenRead(Norm(path)), ct);

    public async Task<Stream> OpenWriteAsync(string path, CancellationToken ct = default)
        => await Task.Run(() => (Stream)_client.OpenWrite(Norm(path)), ct);

    public async Task CreateDirectoryAsync(string path, CancellationToken ct = default)
        => await Task.Run(() => _client.CreateDirectory(Norm(path)), ct);

    public async Task MoveAsync(string sourcePath, string destPath, CancellationToken ct = default)
        => await Task.Run(() => _client.RenameFile(Norm(sourcePath), Norm(destPath)), ct);

    /// <summary>SFTP não tem cópia remota — baixa e sobe em buffer.</summary>
    public async Task CopyAsync(string sourcePath, string destPath, CancellationToken ct = default)
    {
        await using var src = await OpenReadAsync(sourcePath, ct);
        await using var dst = await OpenWriteAsync(destPath, ct);
        await src.CopyToAsync(dst, ct);
    }

    public async Task DeleteAsync(string path, CancellationToken ct = default)
        => await Task.Run(() =>
        {
            var f = _client.Get(Norm(path));
            if (f.IsDirectory) _client.DeleteDirectory(Norm(path)); else _client.DeleteFile(Norm(path));
        }, ct);

    public void Dispose()
    {
        if (_client.IsConnected) _client.Disconnect();
        _client.Dispose();
    }
}
