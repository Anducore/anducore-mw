using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace MediaWorks.App.Views;

/// <summary>
/// Mapa interativo (WebView2 + Leaflet/OpenStreetMap) com marcadores dos
/// arquivos que têm GPS no EXIF. Requer o WebView2 Runtime e internet
/// para os tiles — sem eles mostra uma mensagem de fallback.
/// </summary>
public partial class MapWindow
{
    public sealed record Marker(double Lat, double Lon, string Name);

    private readonly List<Marker> _markers;

    public MapWindow(IEnumerable<Marker> markers)
    {
        _markers = markers.ToList();
        InitializeComponent();
        Loaded += async (_, _) => await InitAsync();
    }

    private async Task InitAsync()
    {
        try
        {
            _ = Microsoft.Web.WebView2.Core.CoreWebView2Environment
                .GetAvailableBrowserVersionString(); // lança se runtime ausente
            await Web.EnsureCoreWebView2Async();
            Web.CoreWebView2.NavigateToString(BuildHtml());
            StatusText.Visibility = Visibility.Collapsed;
        }
        catch
        {
            StatusText.Text =
                "WebView2 Runtime não encontrado — instale-o para usar o mapa.\n" +
                "(O menu de contexto do arquivo tem \"Abrir no mapa\" no navegador.)";
        }
    }

    private string BuildHtml()
    {
        var cLat = _markers.Count > 0 ? _markers.Average(m => m.Lat) : 0.0;
        var cLon = _markers.Count > 0 ? _markers.Average(m => m.Lon) : 0.0;
        var pts = new StringBuilder();
        foreach (var m in _markers)
            pts.Append($"L.marker([{m.Lat.ToString(System.Globalization.CultureInfo.InvariantCulture)}," +
                       $"{m.Lon.ToString(System.Globalization.CultureInfo.InvariantCulture)}])" +
                       $".addTo(map).bindPopup({JsonSerializer.Serialize(m.Name)});\n");
        return $$"""
            <!doctype html><html><head><meta charset="utf-8"/>
            <link rel="stylesheet" href="https://unpkg.com/leaflet@1.9.4/dist/leaflet.css"/>
            <script src="https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"></script>
            <style>html,body,#map{height:100%;margin:0;background:#1a1a1e}</style>
            </head><body><div id="map"></div><script>
            var map=L.map('map').setView([{{cLat.ToString(System.Globalization.CultureInfo.InvariantCulture)}},{{cLon.ToString(System.Globalization.CultureInfo.InvariantCulture)}}],{{(_markers.Count == 1 ? 13 : 4)}});
            L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png',
                {maxZoom:19,attribution:'© OpenStreetMap'}).addTo(map);
            {{pts}}
            </script></body></html>
            """;
    }
}
