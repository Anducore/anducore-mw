using MediaWorks.Core.Entities;
using MediaWorks.Services;
using Xunit;

namespace MediaWorks.Tests;

/// <summary>FormatFilter é estado global estático — cada teste reseta no fim.</summary>
public class FormatFilterTests : IDisposable
{
    public void Dispose() => FormatFilter.SetDisabled([]);

    private static FileItem File(string name) =>
        new() { Name = name, Extension = name.Split('.')[^1] };

    [Fact]
    public void SemDesabilitadosNaoFiltra()
    {
        var files = new List<FileItem> { File("a.jpg"), File("b.mp4") };
        Assert.Equal(2, FormatFilter.Enabled(files, f => f.Extension).Count);
    }

    [Fact]
    public void ExtensaoDesabilitadaSomeDaLista()
    {
        FormatFilter.SetDisabled(["jpg"]);
        var files = new List<FileItem> { File("a.jpg"), File("b.png"), File("c.JPEG") };
        var kept = FormatFilter.Enabled(files, f => f.Extension);
        Assert.Equal(2, kept.Count);
        Assert.Equal("b.png", kept[0].Name);
        Assert.Equal("c.JPEG", kept[1].Name);
    }

    [Fact]
    public void IsEnabledAceitaComESemPontoECaseInsensitive()
    {
        FormatFilter.SetDisabled(["JPG"]);
        Assert.False(FormatFilter.IsEnabled("jpg"));
        Assert.False(FormatFilter.IsEnabled(".jpg"));
        Assert.False(FormatFilter.IsEnabled("JPG"));
        Assert.True(FormatFilter.IsEnabled("png"));
        Assert.True(FormatFilter.IsEnabled(null));
        Assert.True(FormatFilter.IsEnabled(""));
    }

    [Fact]
    public void SerializeParseRoundTrip()
    {
        FormatFilter.SetDisabled([".PNG", "jpg", "  raw "]);
        var csv = FormatFilter.Serialize();
        Assert.Equal("jpg,png,raw", csv);

        FormatFilter.SetDisabled([]);
        FormatFilter.Parse(csv);
        Assert.False(FormatFilter.IsEnabled("png"));
        Assert.True(FormatFilter.IsEnabled("mp4"));

        FormatFilter.Parse(null);
        FormatFilter.Parse("");
        Assert.Empty(FormatFilter.Disabled);
    }

    [Fact]
    public void SetDisabledNormalizaEntrada()
    {
        FormatFilter.SetDisabled([" .CR2 ", "CR3", "..tif"]);
        Assert.Equal(["cr2", "cr3", "tif"], FormatFilter.Disabled.Order().ToArray());
    }
}
