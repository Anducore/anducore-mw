using System.Text;
using MediaWorks.Services.Thumbnails;
using Xunit;

namespace MediaWorks.Tests;

public class Model3DTests
{
    // cubo unitário em STL ascii (2 triângulos por face, 12 tris)
    private const string CubeStl = """
        solid cube
          facet normal 0 0 -1
            outer loop
              vertex 0 0 0
              vertex 1 0 0
              vertex 1 1 0
            endloop
          endfacet
          facet normal 0 0 -1
            outer loop
              vertex 0 0 0
              vertex 1 1 0
              vertex 0 1 0
            endloop
          endfacet
          facet normal 0 0 1
            outer loop
              vertex 0 0 1
              vertex 1 1 1
              vertex 1 0 1
            endloop
          endfacet
          facet normal 0 0 1
            outer loop
              vertex 0 0 1
              vertex 0 1 1
              vertex 1 1 1
            endloop
          endfacet
          facet normal 0 -1 0
            outer loop
              vertex 0 0 0
              vertex 1 0 0
              vertex 1 0 1
            endloop
          endfacet
          facet normal 0 -1 0
            outer loop
              vertex 0 0 0
              vertex 1 0 1
              vertex 0 0 1
            endloop
          endfacet
          facet normal 0 1 0
            outer loop
              vertex 0 1 0
              vertex 1 1 1
              vertex 1 1 0
            endloop
          endfacet
          facet normal 0 1 0
            outer loop
              vertex 0 1 0
              vertex 0 1 1
              vertex 1 1 1
            endloop
          endfacet
          facet normal -1 0 0
            outer loop
              vertex 0 0 0
              vertex 0 1 0
              vertex 0 1 1
            endloop
          endfacet
          facet normal -1 0 0
            outer loop
              vertex 0 0 0
              vertex 0 1 1
              vertex 0 0 1
            endloop
          endfacet
          facet normal 1 0 0
            outer loop
              vertex 1 0 0
              vertex 1 1 1
              vertex 1 1 0
            endloop
          endfacet
          facet normal 1 0 0
            outer loop
              vertex 1 0 0
              vertex 1 0 1
              vertex 1 1 1
            endloop
          endfacet
        endsolid cube
        """;

    private const string CubeObj = """
        v 0 0 0
        v 1 0 0
        v 1 1 0
        v 0 1 0
        v 0 0 1
        v 1 0 1
        v 1 1 1
        v 0 1 1
        f 1 3 2
        f 1 4 3
        f 5 7 6
        f 5 8 7
        f 1 6 2
        f 1 5 6
        f 2 7 3
        f 2 6 7
        f 3 8 4
        f 3 7 8
        f 4 5 1
        f 4 8 5
        """;

    [Fact]
    public void StlAsciiRenderiza()
    {
        var bmp = Model3DThumbnailService.Render(".stl",
            Encoding.ASCII.GetBytes(CubeStl), 256);
        Assert.NotNull(bmp);
        // o render deve ter pixels não-fundo (cor do cubo ≠ fundo escuro)
        var bg = bmp!.GetPixel(2, 2);
        var hasModelPixel = false;
        for (var y = 0; y < 256 && !hasModelPixel; y += 8)
            for (var x = 0; x < 256; x += 8)
            {
                var p = bmp.GetPixel(x, y);
                if (p.Blue > bg.Blue + 20) { hasModelPixel = true; break; }
            }
        Assert.True(hasModelPixel);
    }

    [Fact]
    public void ObjRenderiza()
    {
        var bmp = Model3DThumbnailService.Render(".obj",
            Encoding.UTF8.GetBytes(CubeObj), 256);
        Assert.NotNull(bmp);
    }

    [Fact]
    public void FormatoNaoSuportadoRetornaNull()
    {
        Assert.Null(Model3DThumbnailService.Render(".glb", new byte[100], 256));
        Assert.Null(Model3DThumbnailService.Render(".stl", new byte[10], 256));
    }
}
