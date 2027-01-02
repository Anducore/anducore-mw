using MediaWorks.Core;
using Microsoft.Data.Sqlite;

namespace MediaWorks.Data;

/// <summary>
/// Resolução de <c>Data Source</c> SQLite: caminhos relativos são ancorados em
/// <see cref="AppPaths.DataDir"/> — no modo portátil isso é <c>&lt;exe&gt;\Data</c>,
/// então um catálogo "Data Source=MediaWorks.mwdb" viaja junto com o app
/// (pendrive troca de letra sem quebrar a conexão).
/// </summary>
public static class SqliteDataSource
{
    /// <summary>Resolve um valor de Data Source para caminho absoluto.</summary>
    public static string ResolveFile(string path) => Path.GetFullPath(
        Path.IsPathRooted(path) ? path : Path.Combine(AppPaths.DataDir, path));

    /// <summary>Extrai o Data Source se ele aponta para um arquivo local real.</summary>
    public static string? ExtractFile(string connectionString)
    {
        try
        {
            var ds = new SqliteConnectionStringBuilder(connectionString).DataSource?.Trim();
            if (string.IsNullOrEmpty(ds) || ds.StartsWith(':') ||
                ds.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                return null;
            return ResolveFile(ds);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Reescreve a connection string com Data Source absoluto.</summary>
    public static string NormalizeConnectionString(string connectionString)
    {
        try
        {
            var b = new SqliteConnectionStringBuilder(connectionString);
            var ds = b.DataSource?.Trim();
            if (string.IsNullOrEmpty(ds) || ds.StartsWith(':') ||
                ds.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                return connectionString;
            b.DataSource = ResolveFile(ds);
            return b.ConnectionString;
        }
        catch (ArgumentException)
        {
            return connectionString;
        }
    }
}
