using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services.Scanning;
using MediaWorks.Storage.Local;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

public class CleanupTests
{
    [Fact]
    public async Task RemoveMissing_RemoveApenasArquivosQueSumiram()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"mwclean_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var presente = Path.Combine(dir, "presente.jpg");
        var ausente = Path.Combine(dir, "ausente.jpg");
        File.WriteAllBytes(presente, [1]);
        try
        {
            var options = new DbContextOptionsBuilder<CatalogContext>()
                .UseInMemoryDatabase($"clean_{Guid.NewGuid():N}").Options;
            long idPresente, idAusente;
            await using (var ctx = new CatalogContext(options))
            {
                var vol = new CatalogVolume
                { Kind = VolumeKind.Local, Label = "t", RootPath = dir, SerialOrEndpoint = "s" };
                var folder = new CatalogFolder { Volume = vol, Name = "t", RelativePath = "" };
                var f1 = new FileItem { Folder = folder, Name = "presente.jpg", Extension = "jpg", Kind = FileKind.Image, Size = 1 };
                var f2 = new FileItem { Folder = folder, Name = "ausente.jpg", Extension = "jpg", Kind = FileKind.Image, Size = 1 };
                ctx.Files.AddRange(f1, f2);
                await ctx.SaveChangesAsync();
                idPresente = f1.Id; idAusente = f2.Id;
            }

            var scan = new ScanService(options);
            var task = new MediaWorks.Core.Tasks.TaskItem
            {
                Id = 1, Name = "t", Kind = TaskKind.Scan
            };
            var removed = await scan.RemoveMissingAsync(
                new LocalStorageProvider(), task, CancellationToken.None);

            Assert.Equal(1, removed);
            await using var ctx2 = new CatalogContext(options);
            Assert.True(await ctx2.Files.AnyAsync(f => f.Id == idPresente));
            Assert.False(await ctx2.Files.AnyAsync(f => f.Id == idAusente));
        }
        finally { Directory.Delete(dir, true); }
    }
}
