using MediaWorks.Services.Editing;

namespace MediaWorks.Tests;

public class BatchRenameServiceTests
{
    [Theory]
    [InlineData("*", "foto.jpg", 0, "foto.jpg")]
    [InlineData("*_###", "foto.jpg", 0, "foto_001.jpg")]
    [InlineData("img_##", "foto.png", 4, "img_05.png")]
    [InlineData("*.*", "foto.jpg", 0, "foto.jpg")]
    [InlineData("novo", "foto.jpg", 0, "novo.jpg")]
    [InlineData("*.webp", "foto.jpg", 0, "foto.webp")]
    [InlineData("#", "a.bmp", 99, "100.bmp")]
    public void PadraoGeraNomeEsperado(string pattern, string original, int idx, string esperado)
        => Assert.Equal(esperado, BatchRenameService.Apply(pattern, original, idx));

    [Fact]
    public void PreviewRespeitaLimiteEOrdem()
    {
        var prev = BatchRenameService.Preview(
            ["a.jpg", "b.jpg", "c.jpg", "d.jpg", "e.jpg", "f.jpg"], "x#").ToList();
        Assert.Equal(5, prev.Count);
        Assert.Equal(("a.jpg", "x1.jpg"), prev[0]);
        Assert.Equal(("e.jpg", "x5.jpg"), prev[4]);
    }
}
