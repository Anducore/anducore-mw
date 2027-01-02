using MediaWorks.Data;
using MediaWorks.Core.Entities;
using MediaWorks.Core.Tasks;
using MediaWorks.Services.Scanning;
using MediaWorks.Storage.Local;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MediaWorks.Tests;

public class FolderIndexTests
{
    private static DbContextOptions<CatalogContext> Options() =>
        new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"nav_{Guid.NewGuid():N}").Options;

    private static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "mw-nav-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public async Task EnsureFolder_CriaVolumeECadeia_E_Reutiliza()
    {
        var dir = TempDir();
        try
        {
            var sub = Path.Combine(dir, "fotos", "2024");
            Directory.CreateDirectory(sub);
            var options = Options();
            var scan = new ScanService(options);

            var folder = await scan.EnsureFolderAsync(sub);
            Assert.Equal("2024", folder.Name);
            Assert.Equal(
                Path.GetRelativePath(Path.GetPathRoot(sub)!, sub).Replace('\\', '/'),
                folder.RelativePath);

            await using var ctx = new CatalogContext(options);
            var vol = await ctx.Volumes.SingleAsync();
            Assert.Equal(Path.GetPathRoot(sub), vol.RootPath);
            Assert.Equal(VolumeKind.Local, vol.Kind);
            // cadeia completa da raiz até 2024 (raiz + cada segmento)
            var expected = folder.RelativePath.Split('/').Length + 1;
            Assert.Equal(expected, await ctx.Folders.CountAsync());

            // segunda chamada não duplica
            var again = await scan.EnsureFolderAsync(sub);
            Assert.Equal(folder.Id, again.Id);
            await using var ctx2 = new CatalogContext(options);
            Assert.Equal(1, await ctx2.Volumes.CountAsync());
            Assert.Equal(expected, await ctx2.Folders.CountAsync());
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task EnsureFolder_PrefereVolumeCatalogadoDePrefixoMaisLongo()
    {
        var dir = TempDir();
        try
        {
            var options = Options();
            // volume existente ancorado no próprio dir (como um scan antigo)
            await using (var ctx = new CatalogContext(options))
            {
                ctx.Volumes.Add(new CatalogVolume
                { Kind = VolumeKind.Local, Label = "v", RootPath = dir, SerialOrEndpoint = "s" });
                await ctx.SaveChangesAsync();
            }
            var scan = new ScanService(options);
            var sub = Path.Combine(dir, "sub");
            Directory.CreateDirectory(sub);
            var folder = await scan.EnsureFolderAsync(sub);

            await using var ctx2 = new CatalogContext(options);
            Assert.Equal(1, await ctx2.Volumes.CountAsync()); // não criou volume C:\
            var vol = await ctx2.Volumes.SingleAsync();
            Assert.Equal(vol.Id, folder.VolumeId);
            Assert.Equal("sub", folder.RelativePath);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task IndexFolder_SoArquivosDaPasta_SemRecursao()
    {
        var dir = TempDir();
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.jpg"), "x");
            File.WriteAllText(Path.Combine(dir, "b.png"), "x");
            var sub = Path.Combine(dir, "filha");
            Directory.CreateDirectory(sub);
            File.WriteAllText(Path.Combine(sub, "c.jpg"), "x");

            var options = Options();
            var scan = new ScanService(options);
            var folder = await scan.EnsureFolderAsync(dir);
            var pending = await scan.IndexFolderAsync(
                new LocalStorageProvider(), folder.Id, null, CancellationToken.None);

            await using var ctx = new CatalogContext(options);
            Assert.Equal(2, await ctx.Files.CountAsync(f => f.FolderId == folder.Id));
            // a pasta filha existe na cadeia? não — EnsureFolder só materializa o caminho
            Assert.Equal(2, pending.Count); // as duas sem thumb
            Assert.DoesNotContain(await ctx.Files.ToListAsync(), f => f.Name == "c.jpg");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task EnsureFolder_RaizDeDrive_VolumeComBarra()
    {
        // "C:" sem barra é drive-relativo ao CWD — volume deve guardar "X:\"
        var options = Options();
        var scan = new ScanService(options);
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        var folder = await scan.EnsureFolderAsync(root.TrimEnd('\\'));
        Assert.Equal("", folder.RelativePath);
        await using var ctx = new CatalogContext(options);
        var vol = await ctx.Volumes.SingleAsync();
        Assert.EndsWith("\\", vol.RootPath); // "C:\", nunca "C:"
    }

    [Fact]
    public async Task IndexFolder_RemoveArquivosQueSumiram()
    {
        var dir = TempDir();
        try
        {
            var f = Path.Combine(dir, "vai_sumir.jpg");
            File.WriteAllText(f, "x");
            var options = Options();
            var scan = new ScanService(options);
            var folder = await scan.EnsureFolderAsync(dir);
            await scan.IndexFolderAsync(
                new LocalStorageProvider(), folder.Id, null, CancellationToken.None);
            File.Delete(f);

            await scan.IndexFolderAsync(
                new LocalStorageProvider(), folder.Id, null, CancellationToken.None);
            await using var ctx = new CatalogContext(options);
            Assert.Equal(0, await ctx.Files.CountAsync(fi => fi.FolderId == folder.Id));
        }
        finally { Directory.Delete(dir, true); }
    }
}
