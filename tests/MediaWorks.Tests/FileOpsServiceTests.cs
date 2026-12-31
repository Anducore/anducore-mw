using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using MediaWorks.Storage.Local;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

public class FileOpsServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"mw_test_{Guid.NewGuid():N}");

    public FileOpsServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    // Os testes de FileOps via EF dependem de um banco real (SqlServer/Npgsql);
    // aqui validamos a lógica de caminho e as chamadas ao provider diretamente.
    [Fact]
    public void AbsolutePathCombinaVolumePastaENome()
    {
        var f = new FileItem
        {
            Name = "a.jpg",
            Folder = new CatalogFolder
            {
                RelativePath = "Fotos/2024",
                Volume = new CatalogVolume { RootPath = @"C:\Fotos", Kind = VolumeKind.Local, Label = "x", SerialOrEndpoint = "s" }
            }
        };
        Assert.Equal(Path.Combine(@"C:\Fotos", "Fotos", "2024", "a.jpg"), FileOpsService.AbsolutePath(f));
    }

    [Fact]
    public async Task LocalProviderMoveDeletaECopia()
    {
        var p = new LocalStorageProvider();
        var src = Path.Combine(_dir, "a.txt");
        var dst = Path.Combine(_dir, "b.txt");
        File.WriteAllText(src, "hello");

        await p.CopyAsync(src, dst);
        Assert.True(File.Exists(dst));

        var dst2 = Path.Combine(_dir, "c.txt");
        await p.MoveAsync(dst, dst2);
        Assert.False(File.Exists(dst));
        Assert.True(File.Exists(dst2));

        await p.DeleteAsync(dst2);
        Assert.False(File.Exists(dst2));
        Assert.True(File.Exists(src));
    }
}
