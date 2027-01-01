namespace MediaWorks.Data;

/// <summary>Engines de catálogo suportadas.</summary>
public enum CatalogProvider
{
    SqlServer = 0,
    PostgreSql,
    Oracle,
    MySql,
    /// <summary>
    /// Arquivo local embutido — opt-in para uso doméstico/portátil.
    /// Single-instance: não suporta acesso concorrente de várias instâncias.
    /// </summary>
    Sqlite,
    /// <summary>Reservado para testes unitários — nunca oferecido na UI.</summary>
    InMemory = 99
}

public sealed record CatalogOptions(CatalogProvider Provider, string ConnectionString)
{
    /// <summary>Catálogo local padrão: SQL Server LocalDB embutido.</summary>
    public static CatalogOptions LocalDbDefault { get; } = new(
        CatalogProvider.SqlServer,
        @"Server=(localdb)\MSSQLLocalDB;Database=MediaWorks;Integrated Security=true;MultipleActiveResultSets=true");
}
