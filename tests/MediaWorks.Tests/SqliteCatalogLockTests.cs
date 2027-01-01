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
