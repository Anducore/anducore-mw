using MediaWorks.Data;
using MediaWorks.Services;
using Xunit;

namespace MediaWorks.Tests;

public class SqliteCatalogLockTests
{
    [Fact]
    public void DatabaseFile_ParsesDataSource()
    {
        var p = SqliteCatalogLock.DatabaseFile("Data Source=C:/cat/fotos.mwdb");
        Assert.EndsWith("fotos.mwdb", p);
    }

    [Fact]
    public void DatabaseFile_IgnoresNonFile()
    {
        Assert.Null(SqliteCatalogLock.DatabaseFile("Server=.;Database=x"));
        Assert.Null(SqliteCatalogLock.DatabaseFile("Data Source=:memory:"));
    }

    [Fact]
    public void AppliesTo_OnlySqliteWithFile()
    {
        Assert.True(SqliteCatalogLock.AppliesTo(new CatalogOptions(CatalogProvider.Sqlite, "Data Source=x.db")));
        Assert.False(SqliteCatalogLock.AppliesTo(new CatalogOptions(CatalogProvider.SqlServer, "Server=.")));
        Assert.False(SqliteCatalogLock.AppliesTo(null));
    }

    [Fact]
    public void TryAcquire_BlocksSecondInstance_UntilRelease()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mw-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var db = Path.Combine(dir, "cat.mwdb");
        try
        {
            using var a = new SqliteCatalogLock();
            Assert.True(a.TryAcquire(db));

            using var b = new SqliteCatalogLock();
            Assert.False(b.TryAcquire(db)); // segunda instância bloqueada

            a.Release();
            Assert.True(b.TryAcquire(db)); // liberado após release
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Release_RemovesLockfile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mw-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var db = Path.Combine(dir, "cat.mwdb");
        try
        {
            var a = new SqliteCatalogLock();
            a.TryAcquire(db);
            Assert.True(File.Exists(db + ".mwlock"));
            a.Dispose();
            Assert.False(File.Exists(db + ".mwlock"));
        }
        finally { Directory.Delete(dir, true); }
    }
}

public class SqliteDataSourceTests
{
    [Fact]
    public void ResolveFile_Absolute_PassesThrough()
        => Assert.Equal(Path.GetFullPath("C:/cat/x.db"),
            SqliteDataSource.ResolveFile("C:/cat/x.db"));

    [Fact]
    public void ResolveFile_Relative_AnchorsInDataDir()
        => Assert.Equal(Path.Combine(MediaWorks.Core.AppPaths.DataDir, "cat", "x.db"),
            SqliteDataSource.ResolveFile(Path.Combine("cat", "x.db")));

    [Fact]
    public void ExtractFile_Relative_ResolvesAbsolute()
    {
        var f = SqliteDataSource.ExtractFile("Data Source=fotos.mwdb");
        Assert.NotNull(f);
        Assert.True(Path.IsPathRooted(f));
        Assert.EndsWith("fotos.mwdb", f);
    }

    [Fact]
    public void ExtractFile_SkipsMemoryAndUri()
    {
        Assert.Null(SqliteDataSource.ExtractFile("Data Source=:memory:"));
        Assert.Null(SqliteDataSource.ExtractFile("Data Source=file:memdb1?mode=memory&cache=shared"));
    }

    [Fact]
    public void Normalize_KeepsNonFile_AndResolvesRelative()
    {
        Assert.Equal("Data Source=:memory:",
            SqliteDataSource.NormalizeConnectionString("Data Source=:memory:"));
        var n = SqliteDataSource.NormalizeConnectionString("Data Source=rel.mwdb;Mode=ReadWriteCreate");
        Assert.Contains("Mode=ReadWriteCreate", n);
        var resolved = SqliteDataSource.ExtractFile(n);
        Assert.Equal(Path.Combine(MediaWorks.Core.AppPaths.DataDir, "rel.mwdb"), resolved);
    }
}
