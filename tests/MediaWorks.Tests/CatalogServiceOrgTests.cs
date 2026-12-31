using MediaWorks.Core.Entities;
using MediaWorks.Data;
using MediaWorks.Services;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Tests;

public class CatalogServiceOrgTests
{
    private static (CatalogService svc, DbContextOptions<CatalogContext> options) NewService()
    {
        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"org_{Guid.NewGuid():N}")
            .Options;
        return (new CatalogService(options), options);
    }

    private static async Task<long> SeedFileAsync(DbContextOptions<CatalogContext> options, string name)
    {
        await using var ctx = new CatalogContext(options);
        var file = new FileItem
        {
            Folder = new CatalogFolder
            {
                Volume = new CatalogVolume
                {
                    Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s"
                },
                Name = "f", RelativePath = "f"
            },
            Name = name, Extension = "jpg", Kind = FileKind.Image, Size = 1
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();
        return file.Id;
    }

    [Fact]
    public async Task SetRatingAtualizaTodosOsArquivos()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "a.jpg");
        var id2 = await SeedFileAsync(options, "b.jpg");

        await svc.SetRatingAsync([id1, id2], 4);

        await using var ctx = new CatalogContext(options);
        Assert.Equal(2, await ctx.Files.CountAsync(f => f.Rating == 4));
    }

    [Fact]
    public async Task AddKeywordsCriaELigaSemDuplicar()
    {
        var (svc, options) = NewService();
        var id = await SeedFileAsync(options, "a.jpg");

        await svc.AddKeywordsAsync([id], ["viagem", "Viagem", " praia "]);
        await svc.AddKeywordsAsync([id], ["viagem"]); // repetida — não duplica

        await using var ctx = new CatalogContext(options);
        Assert.Equal(2, await ctx.Keywords.CountAsync());
        Assert.Equal(2, await ctx.FileKeywords.CountAsync(fk => fk.FileItemId == id));
    }

    [Fact]
    public async Task AnnotationCriaEAtualiza()
    {
        var (svc, options) = NewService();
        var id = await SeedFileAsync(options, "a.jpg");

        await svc.SetAnnotationAsync(id, "primeira nota");
        Assert.Equal("primeira nota", await svc.GetAnnotationAsync(id));

        await svc.SetAnnotationAsync(id, "nota editada");
        Assert.Equal("nota editada", await svc.GetAnnotationAsync(id));
        await using var ctx = new CatalogContext(options);
        Assert.Equal(1, await ctx.Annotations.CountAsync());
    }

    [Fact]
    public async Task BuscaEncontraPorNomeKeywordEAnotacao()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "praia.jpg");
        var id2 = await SeedFileAsync(options, "montanha.png");
        await svc.AddKeywordsAsync([id2], ["viagem"]);
        await svc.SetAnnotationAsync(id2, "foto do pôr do sol");

        Assert.Single(await svc.SearchFilesAsync("praia"));
        Assert.Single(await svc.SearchFilesAsync("viagem"));
        Assert.Single(await svc.SearchFilesAsync("pôr"));
        Assert.Empty(await svc.SearchFilesAsync("inexistente"));
        Assert.Empty(await svc.SearchFilesAsync("   "));
    }

    [Fact]
    public async Task GaleriasCriamAdicionamSemDuplicarELeEmOrdem()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "a.jpg");
        var id2 = await SeedFileAsync(options, "b.jpg");

        var gal = await svc.CreateGalleryAsync("Favoritas");
        Assert.NotNull(gal);

        await svc.AddToGalleryAsync(gal!.Id, [id1, id2]);
        await svc.AddToGalleryAsync(gal.Id, [id1]); // duplicata ignorada

        var files = await svc.GetGalleryFilesAsync(gal.Id);
        Assert.Equal(2, files.Count);
        Assert.Equal("a.jpg", files[0].Name); // SortOrder crescente

        var list = await svc.GetGalleriesAsync();
        Assert.Single(list);
        Assert.Equal("Favoritas", list[0].Name);
    }

    [Fact]
    public async Task ColorLabelFlagEFavoritas()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "a.jpg");
        var id2 = await SeedFileAsync(options, "b.jpg");

        await svc.SetColorLabelAsync([id1], "red");
        await svc.SetFlagAsync([id1, id2], -1);
        await svc.SetRatingAsync([id1], 5);

        await using var ctx = new CatalogContext(options);
        var f1 = await ctx.Files.FindAsync(id1);
        Assert.Equal("red", f1!.ColorLabel);
        Assert.Equal((sbyte)-1, f1.Flag);

        var favs = await svc.GetFavoritesAsync();
        Assert.Single(favs);
        Assert.Equal("a.jpg", favs[0].Name);
    }

    [Fact]
    public async Task DuplicatasPorPHashProximo()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "a.jpg");
        var id2 = await SeedFileAsync(options, "b.jpg");
        var id3 = await SeedFileAsync(options, "c.jpg");

        await using (var ctx = new CatalogContext(options))
        {
            ctx.Thumbnails.Add(new Thumbnail { FileItemId = id1, Width = 1, Height = 1, PHash = 0xFF00FF00FF00FF00 });
            ctx.Thumbnails.Add(new Thumbnail { FileItemId = id2, Width = 1, Height = 1, PHash = 0xFF00FF00FF00FF01 }); // 1 bit
            ctx.Thumbnails.Add(new Thumbnail { FileItemId = id3, Width = 1, Height = 1, PHash = 0x0000FFFF0000FFFF }); // distante
            await ctx.SaveChangesAsync();
        }

        var dups = await svc.FindDuplicatesAsync();
        Assert.Equal(2, dups.Count);
        Assert.DoesNotContain(dups, f => f.Id == id3);
    }

    [Fact]
    public async Task BusquedasGuardadasUpsertYBorrado()
    {
        var (svc, options) = NewService();

        var s1 = await svc.SaveSearchAsync("viagem", "{\"term\":\"viagem\"}");
        Assert.NotNull(s1);
        // mismo nombre → actualiza, no duplica
        var s2 = await svc.SaveSearchAsync("viagem", "{\"term\":\"playa\"}");
        Assert.Equal(s1!.Id, s2!.Id);

        var list = await svc.GetSavedSearchesAsync();
        Assert.Single(list);
        Assert.Contains("playa", list[0].CriteriaJson);

        await svc.DeleteSavedSearchAsync(s1.Id);
        Assert.Empty(await svc.GetSavedSearchesAsync());
    }

    [Fact]
    public async Task CamposDeUsuarioUpsertYLectura()
    {
        var (svc, options) = NewService();
        var id = await SeedFileAsync(options, "a.jpg");

        var campo = await svc.CreateUserFieldAsync("localización", "texto");
        Assert.NotNull(campo);

        await svc.SetFieldValueAsync(id, campo!.Id, "Kioto");
        await svc.SetFieldValueAsync(id, campo.Id, "Osaka"); // upsert

        var vals = await svc.GetFileFieldValuesAsync(id);
        Assert.Single(vals);
        Assert.Equal(("localización", "Osaka"), (vals[0].Field, vals[0].Value));

        var campos = await svc.GetUserFieldsAsync();
        Assert.Single(campos);
    }

    [Fact]
    public async Task ArquivosPorKeyword()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "a.jpg");
        var id2 = await SeedFileAsync(options, "b.jpg");
        await svc.AddKeywordsAsync([id1], ["praia"]);
        await svc.AddKeywordsAsync([id2], ["montanha"]);

        var praia = await svc.GetFilesByKeywordAsync("praia");
        Assert.Single(praia);
        Assert.Equal("a.jpg", praia[0].Name);
        Assert.Empty(await svc.GetFilesByKeywordAsync("inexistente"));
    }

    [Fact]
    public async Task GaleriaRemoveItensEApaga()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "a.jpg");
        var id2 = await SeedFileAsync(options, "b.jpg");
        var gal = await svc.CreateGalleryAsync("G");
        await svc.AddToGalleryAsync(gal!.Id, [id1, id2]);

        await svc.RemoveFromGalleryAsync(gal.Id, [id1]);
        var files = await svc.GetGalleryFilesAsync(gal.Id);
        Assert.Single(files);
        Assert.Equal("b.jpg", files[0].Name);

        await svc.DeleteGalleryAsync(gal.Id);
        Assert.Empty(await svc.GetGalleriesAsync());
        await using var ctx = new CatalogContext(options);
        Assert.Equal(2, await ctx.Files.CountAsync()); // arquivos preservados
    }

    [Fact]
    public async Task SimilaresOrdenadosPorDistancia()
    {
        var (svc, options) = NewService();
        var id1 = await SeedFileAsync(options, "ref.jpg");
        var id2 = await SeedFileAsync(options, "perto.jpg");
        var id3 = await SeedFileAsync(options, "longe.jpg");

        await using (var ctx = new CatalogContext(options))
        {
            ctx.Thumbnails.Add(new Thumbnail { FileItemId = id1, Width = 1, Height = 1, PHash = 0xFF00FF00FF00FF00 });
            ctx.Thumbnails.Add(new Thumbnail { FileItemId = id2, Width = 1, Height = 1, PHash = 0xFF00FF00FF00FF03 }); // 2 bits
            ctx.Thumbnails.Add(new Thumbnail { FileItemId = id3, Width = 1, Height = 1, PHash = 0x00FF00FF00FF00FF }); // distante
            await ctx.SaveChangesAsync();
        }

        var sims = await svc.FindSimilarAsync(id1, maxDistance: 8);
        Assert.Single(sims);
        Assert.Equal("perto.jpg", sims[0].Name);
    }

    [Fact]
    public async Task OperacoesSemCatalogoNaoFalham()
    {
        var svc = new CatalogService(new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"org_{Guid.NewGuid():N}").Options);
        svc.Close();
        await svc.SetRatingAsync([1], 3);
        await svc.AddKeywordsAsync([1], ["x"]);
        Assert.Null(await svc.GetAnnotationAsync(1));
    }
}

public class SimilarColorTests
{
    private static (CatalogService svc, DbContextOptions<CatalogContext> options) NewService()
    {
        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"color_{Guid.NewGuid():N}")
            .Options;
        return (new CatalogService(options), options);
    }

    private static async Task<long> SeedWithColorAsync(
        DbContextOptions<CatalogContext> options, string name, int? avgColor)
    {
        await using var ctx = new CatalogContext(options);
        var file = new FileItem
        {
            Folder = new CatalogFolder
            {
                Volume = new CatalogVolume
                {
                    Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s"
                },
                Name = "f", RelativePath = "f"
            },
            Name = name, Extension = "jpg", Kind = FileKind.Image, Size = 1,
            Thumbnail = new Thumbnail { Width = 8, Height = 8, Data = [1], AvgColor = avgColor }
        };
        ctx.Files.Add(file);
        await ctx.SaveChangesAsync();
        return file.Id;
    }

    [Fact]
    public void ColorDistancePretoBrancoEh441()
    {
        Assert.Equal(441, CatalogService.ColorDistance(0x000000, 0xFFFFFF));
        Assert.Equal(0, CatalogService.ColorDistance(0x336699, 0x336699));
    }

    [Fact]
    public async Task FindSimilarByColorOrdenaPorDistancia()
    {
        var (svc, options) = NewService();
        var src = await SeedWithColorAsync(options, "src.jpg", 0xFF0000);   // vermelho
        await SeedWithColorAsync(options, "far.jpg", 0x0000FF);             // azul — longe
        await SeedWithColorAsync(options, "near.jpg", 0xEE1100);            // quase vermelho
        await SeedWithColorAsync(options, "none.jpg", null);                // sem cor — ignora

        var res = await svc.FindSimilarByColorAsync(src);

        Assert.Single(res);
        Assert.Equal("near.jpg", res[0].Name);
    }
}

public class SmartGalleryTests
{
    [Fact]
    public async Task SmartGalleryAplicaRegraEIgnoraAddManual()
    {
        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"smart_{Guid.NewGuid():N}").Options;
        var svc = new CatalogService(options);

        long id1, id2, id3;
        await using (var ctx = new CatalogContext(options))
        {
            var vol = new CatalogVolume { Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s" };
            var folder = new CatalogFolder { Volume = vol, Name = "f", RelativePath = "f" };
            var f1 = new FileItem { Folder = folder, Name = "a.jpg", Extension = "jpg", Kind = FileKind.Image, Rating = 5 };
            var f2 = new FileItem { Folder = folder, Name = "b.jpg", Extension = "jpg", Kind = FileKind.Image, Rating = 1 };
            var f3 = new FileItem { Folder = folder, Name = "c.mp4", Extension = "mp4", Kind = FileKind.Video, Rating = 5 };
            ctx.Files.AddRange(f1, f2, f3);
            var kw = new Keyword { Name = "viagem" };
            f1.FileKeywords.Add(new FileKeyword { Keyword = kw });
            await ctx.SaveChangesAsync();
            (id1, id2, id3) = (f1.Id, f2.Id, f3.Id);
        }

        var g = await svc.CreateSmartGalleryAsync("Top imagens",
            new SmartGalleryRule { Kind = FileKind.Image, MinRating = 4 });
        Assert.NotNull(g);

        var files = await svc.GetGalleryFilesAsync(g!.Id);
        Assert.Single(files);
        Assert.Equal("a.jpg", files[0].Name);

        // galeria inteligente ignora Add/Remove manuais
        await svc.AddToGalleryAsync(g.Id, [id2]);
        files = await svc.GetGalleryFilesAsync(g.Id);
        Assert.Single(files);

        // regra por keyword
        var g2 = await svc.CreateSmartGalleryAsync("Viagem",
            new SmartGalleryRule { Keyword = "viagem" });
        var kwFiles = await svc.GetGalleryFilesAsync(g2!.Id);
        Assert.Single(kwFiles);
        Assert.Equal(id1, kwFiles[0].Id);
    }
}

public class AdvancedSearchTests
{
    [Fact]
    public async Task SearchFilesCriteriaCombinaCampos()
    {
        var options = new DbContextOptionsBuilder<CatalogContext>()
            .UseInMemoryDatabase($"adv_{Guid.NewGuid():N}").Options;
        var svc = new CatalogService(options);
        await using (var ctx = new CatalogContext(options))
        {
            var vol = new CatalogVolume { Kind = VolumeKind.Local, Label = "v", RootPath = "/x", SerialOrEndpoint = "s" };
            var folder = new CatalogFolder { Volume = vol, Name = "f", RelativePath = "f" };
            var f1 = new FileItem { Folder = folder, Name = "praia_01.jpg", Extension = "jpg", Kind = FileKind.Image, Rating = 5, Size = 500 };
            var f2 = new FileItem { Folder = folder, Name = "praia_02.jpg", Extension = "jpg", Kind = FileKind.Image, Rating = 1, Size = 500 };
            var f3 = new FileItem { Folder = folder, Name = "praia_vid.mp4", Extension = "mp4", Kind = FileKind.Video, Rating = 5, Size = 500 };
            ctx.Files.AddRange(f1, f2, f3);
            await ctx.SaveChangesAsync();
        }

        var res = await svc.SearchFilesAsync(new SearchCriteria
        { NameLike = "praia", Kind = FileKind.Image, MinRating = 4 });
        Assert.Single(res);
        Assert.Equal("praia_01.jpg", res[0].Name);

        var todos = await svc.SearchFilesAsync(new SearchCriteria { NameLike = "praia" });
        Assert.Equal(3, todos.Count);
    }
}

public class GpsParseTests
{
    [Fact]
    public void ParseDmsConverteParaDecimal()
    {
        var meta = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
            """{"GPS.GPS Latitude":"35° 41' 22.63\"","GPS.GPS Latitude Ref":"North","GPS.GPS Longitude":"139° 41' 30.00\"","GPS.GPS Longitude Ref":"East"}""")!;
        var g = GpsParser.FromMetadata(meta);
        Assert.NotNull(g);
        Assert.Equal(35.6896, g!.Value.Lat, 3);
        Assert.Equal(139.6917, g.Value.Lon, 3);
    }

    [Fact]
    public void ParseDmsSulNegativo()
    {
        var meta = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
            """{"GPS.GPS Latitude":"22° 54' 10.00\"","GPS.GPS Latitude Ref":"S","GPS.GPS Longitude":"43° 12' 34.00\"","GPS.GPS Longitude Ref":"W"}""")!;
        var g = GpsParser.FromMetadata(meta);
        Assert.NotNull(g);
        Assert.True(g!.Value.Lat < 0);
        Assert.True(g.Value.Lon < 0);
    }
}
