using MediaWorks.Core.Entities;
using MediaWorks.Services;
using Xunit;

namespace MediaWorks.Tests;

public class XmpTests
{
    [Fact]
    public void PacoteXmpContemRatingKeywordsEAnotacao()
    {
        var file = new FileItem
        {
            Name = "foto.jpg", Rating = 4, ColorLabel = "red",
            FileKeywords =
            {
                new FileKeyword { Keyword = new Keyword { Name = "praia" } },
                new FileKeyword { Keyword = new Keyword { Name = "viagem" } }
            }
        };
        var xmp = XmpSidecarService.BuildPacket(file, "Pôr do sol");
        Assert.Contains("<xmp:Rating>4</xmp:Rating>", xmp);
        Assert.Contains("<xmp:Label>Red</xmp:Label>", xmp);
        Assert.Contains("<rdf:li>praia</rdf:li>", xmp);
        Assert.Contains("Pôr do sol", xmp);
        Assert.Contains("x:xmpmeta", xmp);
    }
}
