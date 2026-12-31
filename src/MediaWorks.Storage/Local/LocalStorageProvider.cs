using System.Runtime.CompilerServices;
using MediaWorks.Core.Storage;

namespace MediaWorks.Storage.Local;

/// <summary>Provider de storage para o filesystem local (discos e compartilhamentos UNC montados).</summary>
public class LocalStorageProvider : IStorageProvider
{
    public string Scheme => "local";

    public Task<bool> IsAvailableAsync(CancellationToken ct = default)
        => Task.FromResult(true);

    public Task<StorageEntry?> GetInfoAsync(string path, CancellationToken ct = default)
    {
        if (Directory.Exists(path))
        {
            var d = new DirectoryInfo(path);
            return Task.FromResult<StorageEntry?>(new(
                d.FullName, d.Name, StorageEntryKind.Directory, 0,
                d.LastWriteTimeUtc, d.CreationTimeUtc));
        }
        if (File.Exists(path))
        {
            var f = new FileInfo(path);
            return Task.FromResult<StorageEntry?>(new(
                f.FullName, f.Name, StorageEntryKind.File, f.Length,
                f.LastWriteTimeUtc, f.CreationTimeUtc));
        }
        return Task.FromResult<StorageEntry?>(null);
    }

    public async IAsyncEnumerable<StorageEntry> EnumerateAsync(
        string directoryPath, [EnumeratorCancellation] CancellationToken ct = default)
    {
        IEnumerable<FileSystemInfo> entries;
        try
        {
            entries = new DirectoryInfo(directoryPath).EnumerateFileSystemInfos();
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            yield break; // acesso negado etc. — pasta vazia do ponto de vista do catálogo
        }

        foreach (var e in entries)
        {
            ct.ThrowIfCancellationRequested();
            if (e is DirectoryInfo d)
                yield return new(d.FullName, d.Name, StorageEntryKind.Directory, 0,
                    d.LastWriteTimeUtc, d.CreationTimeUtc);
            else if (e is FileInfo f)
                yield return new(f.FullName, f.Name, StorageEntryKind.File, f.Length,
                    f.LastWriteTimeUtc, f.CreationTimeUtc);
        }
        await Task.CompletedTask;
    }

    public Task<Stream> OpenReadAsync(string path, CancellationToken ct = default)
        => Task.FromResult<Stream>(new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous));

    public Task<Stream> OpenWriteAsync(string path, CancellationToken ct = default)
        => Task.FromResult<Stream>(new FileStream(
            path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous));

    public bool CanWrite => true;

    public Task CreateDirectoryAsync(string path, CancellationToken ct = default)
    {
        Directory.CreateDirectory(path);
        return Task.CompletedTask;
    }

    public Task MoveAsync(string sourcePath, string destPath, CancellationToken ct = default)
    {
        if (Directory.Exists(sourcePath)) Directory.Move(sourcePath, destPath);
        else File.Move(sourcePath, destPath);
        return Task.CompletedTask;
    }

    public Task CopyAsync(string sourcePath, string destPath, CancellationToken ct = default)
    {
        File.Copy(sourcePath, destPath, overwrite: false);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string path, CancellationToken ct = default)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        else File.Delete(path);
        return Task.CompletedTask;
    }
}
