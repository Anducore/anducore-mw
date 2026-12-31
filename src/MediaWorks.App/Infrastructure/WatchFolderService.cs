using System.Collections.Concurrent;
using System.IO;
using MediaWorks.Core.Entities;

namespace MediaWorks.App.Infrastructure;

/// <summary>
/// Observa volumes locais catalogados via FileSystemWatcher e dispara
/// re-scan (com debounce) quando arquivos mudam no disco.
/// </summary>
public sealed class WatchFolderService : IDisposable
{
    private readonly Dictionary<long, FileSystemWatcher> _watchers = new();
    private readonly ConcurrentDictionary<long, string> _pending = new();
    private readonly Func<string, Task> _rescan;
    private readonly Timer _timer;

    public WatchFolderService(Func<string, Task> rescan)
    {
        _rescan = rescan;
        _timer = new Timer(OnTick, null, 3000, 3000);
    }

    /// <summary>Sincroniza watchers com a lista de volumes locais.</summary>
    public void Sync(IEnumerable<CatalogVolume> volumes)
    {
        var local = volumes
            .Where(v => v.Kind == VolumeKind.Local && Directory.Exists(v.RootPath))
            .ToDictionary(v => v.Id);

        foreach (var id in _watchers.Keys.Except(local.Keys).ToList())
        {
            _watchers[id].Dispose();
            _watchers.Remove(id);
        }
        foreach (var (id, vol) in local)
        {
            if (_watchers.ContainsKey(id)) continue;
            var w = new FileSystemWatcher(vol.RootPath)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
                    | NotifyFilters.Size | NotifyFilters.LastWrite,
                EnableRaisingEvents = true
            };
            w.Created += (_, e) => Pending(id, vol.RootPath);
            w.Deleted += (_, e) => Pending(id, vol.RootPath);
            w.Renamed += (_, e) => Pending(id, vol.RootPath);
            w.Changed += (_, e) => Pending(id, vol.RootPath);
            _watchers[id] = w;
        }
    }

    private void Pending(long id, string root) => _pending[id] = root;

    private void OnTick(object? state)
    {
        foreach (var kv in _pending)
        {
            if (!_pending.TryRemove(kv.Key, out var root)) continue;
            _ = _rescan(root); // fire-and-forget; fila serializa
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        foreach (var w in _watchers.Values) w.Dispose();
        _watchers.Clear();
    }
}
