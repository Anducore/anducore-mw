using MediaWorks.Data;

namespace MediaWorks.Services;

/// <summary>
/// Guarda single-instance para catálogos SQLite: mantém um lockfile
/// (<c>&lt;db&gt;.mwlock</c>) aberto com <see cref="FileShare.None"/> enquanto
/// o catálogo está aberto. Uma segunda instância falha imediatamente (em vez
/// de depender do heartbeat de 10 min) e um crash libera o lock pelo SO.
/// </summary>
public sealed class SqliteCatalogLock : IDisposable
{
    private FileStream? _stream;

    public string? LockPath { get; private set; }

    /// <summary>Extrai o caminho do arquivo de uma connection string SQLite.</summary>
    public static string? DatabaseFile(string connectionString)
    {
        foreach (var part in connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2 && kv[0].Trim().Equals("Data Source", StringComparison.OrdinalIgnoreCase))
            {
                var path = kv[1].Trim();
                return path.Length == 0 || path.StartsWith(':') ? null : path;
            }
        }
        return null;
    }

    /// <summary>Tenta adquirir o lock; devolve false se outra instância já o detém.</summary>
    public bool TryAcquire(string databaseFile)
    {
        Release();
        LockPath = databaseFile + ".mwlock";
        try
        {
            _stream = new FileStream(
                LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite,
                FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (IOException)
        {
            _stream = null;
            return false;
        }
    }

    public void Release()
    {
        _stream?.Dispose();
        _stream = null;
    }

    public void Dispose() => Release();

    /// <summary>True se <paramref name="options"/> é SQLite (guarda aplicável).</summary>
    public static bool AppliesTo(CatalogOptions? options)
        => options?.Provider == CatalogProvider.Sqlite;
}
