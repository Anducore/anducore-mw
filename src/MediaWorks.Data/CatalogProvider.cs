namespace MediaWorks.Data;

/// <summary>Engines client/server suportadas para catálogos (SQLite intencionalmente ausente).</summary>
public enum CatalogProvider
{
    SqlServer = 0,
    PostgreSql,
    Oracle,
    MySql
}

public sealed record CatalogOptions(CatalogProvider Provider, string ConnectionString)
{
    /// <summary>Catálogo local padrão: SQL Server LocalDB embutido.</summary>
    public static CatalogOptions LocalDbDefault { get; } = new(
        CatalogProvider.SqlServer,
        @"Server=(localdb)\MSSQLLocalDB;Database=MediaWorks;Integrated Security=true;MultipleActiveResultSets=true");
}
