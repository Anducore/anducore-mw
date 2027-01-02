using MediaWorks.App.Infrastructure;
using MediaWorks.Core.Entities;

namespace MediaWorks.App.ViewModels;

/// <summary>Card de arquivo no grid de thumbnails.</summary>
public class FileCard : ObservableObject
{
    private bool _isSelected;

    public required FileItem Item { get; init; }

    public string Name => Item.Name;
    public string KindBadge => Item.Kind switch
    {
        FileKind.Raw => "RAW",
        FileKind.Model3D => "3D",
        FileKind.Font => "FONT",
        _ => Item.Extension.ToUpperInvariant()
    };
    public string Rating => Item.Rating > 0
        ? new string('★', Item.Rating) + new string('☆', 5 - Item.Rating)
        : "";
    public byte[]? ThumbnailData => Item.Thumbnail?.Data;

    private byte[]? _previewData;
    /// <summary>
    /// Imagem do preview do painel: thumbnail gravada até o preview ampliado
    /// (render sob demanda do original, largura > 256) chegar.
    /// </summary>
    public byte[]? PreviewData
    {
        get => _previewData ?? ThumbnailData;
        set => Set(ref _previewData, value);
    }
    public string? ColorLabel => Item.ColorLabel;
    public string FlagMark => Item.Flag switch { 1 => "✓", -1 => "✗", _ => "" };
    public System.Windows.Media.Brush? FlagColor => Item.Flag switch
    {
        1 => System.Windows.Media.Brushes.LimeGreen,
        -1 => System.Windows.Media.Brushes.Tomato,
        _ => null
    };
    public string VolumeName => Item.Folder?.Volume?.Label ?? "";
    public string Dimensions => Item.Width is not null ? $"{Item.Width} × {Item.Height}" : "";

    private IReadOnlyDictionary<string, string>? _meta;
    /// <summary>Todos os pares de metadados extraídos (EXIF/IPTC/XMP…).</summary>
    public IReadOnlyDictionary<string, string> Metadata => Meta;
    private IReadOnlyDictionary<string, string> Meta => _meta ??=
        Item.MetadataJson is null ? new Dictionary<string, string>()
        : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(Item.MetadataJson)
          ?? new Dictionary<string, string>();

    private string? M(string key) => Meta.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : null;

    /// <summary>Resumo EXIF para o painel de detalhes.</summary>
    public string ExifSummary
    {
        get
        {
            var cam = string.Join(" ", new[] {
                M("Exif IFD0.Make"), M("Exif IFD0.Model") }.Where(x => x is not null));
            var exp = string.Join(" · ", new[] {
                M("Exif SubIFD.F-Number"), M("Exif SubIFD.Exposure Time"),
                M("Exif SubIFD.ISO Speed Ratings") is { } iso ? $"ISO {iso}" : null,
                M("Exif SubIFD.Focal Length") }.Where(x => x is not null));
            var date = M("Exif SubIFD.Date/Time Original") ?? M("Exif IFD0.Date/Time");
            var gps = M("GPS.GPS Latitude") is { } lat && M("GPS.GPS Longitude") is { } lon
                ? $"GPS {lat}, {lon}" : null;
            return string.Join("\n", new[] { cam, exp, date, gps }.Where(x => !string.IsNullOrEmpty(x)));
        }
    }

    private (double Lat, double Lon)? _gps;
    private bool _gpsParsed;

    /// <summary>Coordenadas GPS decimais (EXIF), ou null.</summary>
    public (double Lat, double Lon)? Gps
    {
        get
        {
            if (!_gpsParsed) { _gps = TryParseGps(); _gpsParsed = true; }
            return _gps;
        }
    }

    private (double Lat, double Lon)? TryParseGps()
        => Services.GpsParser.FromMetadata(Meta);

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}
