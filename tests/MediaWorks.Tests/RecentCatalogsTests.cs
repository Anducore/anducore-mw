using MediaWorks.Data;
using MediaWorks.Services;
using Xunit;

namespace MediaWorks.Tests;

public class RecentCatalogsTests
{
    private static CatalogService.RecentCatalog Entry(string cs, string label = "x") =>
        new(CatalogProvider.Sqlite, cs, label);

    [Fact]
    public void MergeRecent_InsereNoTopo_E_RemoveDuplicata()
    {
        var list = new List<CatalogService.RecentCatalog>
        { Entry("Data Source=a.mwdb"), Entry("Data Source=b.mwdb") };
        var opts = new CatalogOptions(CatalogProvider.Sqlite, "Data Source=b.mwdb");

        CatalogService.MergeRecent(list, opts);

        Assert.Single(list, r => r.ConnectionString == "Data Source=b.mwdb");
        Assert.Equal("Data Source=b.mwdb", list[0].ConnectionString);
        Assert.Equal(2, list.Count);
    }

    [Fact]
    public void MergeRecent_PreservaLabelPersonalizado()
    {
        var list = new List<CatalogService.RecentCatalog>
        { Entry("Data Source=a.mwdb", "Pessoal") };

        CatalogService.MergeRecent(list,
            new CatalogOptions(CatalogProvider.Sqlite, "Data Source=a.mwdb"));

        Assert.Equal("Pessoal", list[0].Label);
    }

    [Fact]
    public void MergeRecent_Limita32Entradas()
    {
        var list = Enumerable.Range(0, 40)
            .Select(i => Entry($"Data Source=c{i}.mwdb")).ToList();

        CatalogService.MergeRecent(list,
            new CatalogOptions(CatalogProvider.Sqlite, "Data Source=novo.mwdb"));

        Assert.Equal(32, list.Count);
        Assert.Equal("Data Source=novo.mwdb", list[0].ConnectionString);
    }

    [Fact]
    public void RemoveFromList_RemoveSemApagarOutros()
    {
        var list = new List<CatalogService.RecentCatalog>
        { Entry("Data Source=a.mwdb"), Entry("Data Source=b.mwdb") };

        CatalogService.RemoveFromList(list, Entry("Data Source=a.mwdb"));

        Assert.Single(list);
        Assert.Equal("Data Source=b.mwdb", list[0].ConnectionString);
    }

    [Fact]
    public void MergeRecent_ProvidersDistintosNaoColidem()
    {
        var list = new List<CatalogService.RecentCatalog>
        { new(CatalogProvider.Sqlite, "Data Source=a", "lite"),
          new(CatalogProvider.PostgreSql, "Data Source=a", "pg") };

        CatalogService.RemoveFromList(list, Entry("Data Source=a"));

        Assert.Single(list);
        Assert.Equal(CatalogProvider.PostgreSql, list[0].Provider);
    }
}
