using System.Globalization;
using System.Text.RegularExpressions;

namespace MediaWorks.Services;

/// <summary>Conversão de coordenadas EXIF ("35° 41' 22.63\"" + ref) para decimal.</summary>
public static class GpsParser
{
    /// <summary>Parse DMS + ref N/S/E/W (South/West negativos).</summary>
    public static double? ParseDms(string? dms, string? refDir)
    {
        if (dms is null) return null;
        var m = Regex.Match(dms,
            @"(-?\d+(?:[.,]\d+)?)°\s*(\d+(?:[.,]\d+)?)'\s*(\d+(?:[.,]\d+)?)");
        if (!m.Success) return null;
        double P(int i) => double.Parse(m.Groups[i].Value.Replace(',', '.'),
            CultureInfo.InvariantCulture);
        var v = Math.Abs(P(1)) + P(2) / 60 + P(3) / 3600;
        var neg = dms.TrimStart().StartsWith('-')
            || refDir?.TrimStart().StartsWith('S') == true
            || refDir?.TrimStart().StartsWith('W') == true;
        return neg ? -v : v;
    }

    /// <summary>Extrai lat/lon de um dicionário de metadados EXIF, se houver.</summary>
    public static (double Lat, double Lon)? FromMetadata(IReadOnlyDictionary<string, string> meta)
    {
        meta.TryGetValue("GPS.GPS Latitude", out var lat);
        meta.TryGetValue("GPS.GPS Latitude Ref", out var latRef);
        meta.TryGetValue("GPS.GPS Longitude", out var lon);
        meta.TryGetValue("GPS.GPS Longitude Ref", out var lonRef);
        var la = ParseDms(lat, latRef);
        var lo = ParseDms(lon, lonRef);
        return la is { } a && lo is { } o ? (a, o) : null;
    }
}
