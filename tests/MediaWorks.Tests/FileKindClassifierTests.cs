using MediaWorks.Core.Catalog;
using MediaWorks.Core.Entities;

namespace MediaWorks.Tests;

public class FileKindClassifierTests
{
    [Theory]
    [InlineData("foto.jpg", FileKind.Image)]
    [InlineData("foto.JPEG", FileKind.Image)]
    [InlineData("moderno.avif", FileKind.Image)]
    [InlineData("apple.heic", FileKind.Image)]
    [InlineData("anim.webp", FileKind.Image)]
    [InlineData("IMG_4521.CR3", FileKind.Raw)]
    [InlineData("foto.dng", FileKind.Raw)]
    [InlineData("clip.mp4", FileKind.Video)]
    [InlineData("clip.mkv", FileKind.Video)]
    [InlineData("musica.flac", FileKind.Audio)]
    [InlineData("NotoSans.ttf", FileKind.Font)]
    [InlineData("icon.otf", FileKind.Font)]
    [InlineData("vetor.svg", FileKind.Vector)]
    [InlineData("metafile.wmf", FileKind.Vector)]
    [InlineData("castelo.glb", FileKind.Model3D)]
    [InlineData("peça.stl", FileKind.Model3D)]
    [InlineData("modelo.step", FileKind.Model3D)]
    [InlineData("doc.pdf", FileKind.Document)]
    [InlineData("pack.zip", FileKind.Archive)]
    [InlineData("xyz.unknown", FileKind.Other)]
    [InlineData("semextensao", FileKind.Other)]
    public void ClassificaExtensaoCorretamente(string fileName, FileKind expected)
    {
        Assert.Equal(expected, FileKindClassifier.Classify(fileName));
    }
}
