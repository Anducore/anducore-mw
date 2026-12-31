using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using MediaWorks.App.ViewModels;
using MediaWorks.Services;

namespace MediaWorks.App.Views;

/// <summary>Visualizador de imagem: zoom (rodinha), pan, navegação ←/→, Esc fecha.</summary>
public partial class ViewerWindow
{
    private readonly List<FileCard> _items;
    private int _index;
    private double _zoom = 1.0;

    public ViewerWindow(List<FileCard> items, int startIndex)
    {
        _items = items;
        _index = startIndex;
        InitializeComponent();
        Load();
    }

    private void Load()
    {
        var card = _items[_index];
        var path = FileOpsService.AbsolutePath(card.Item);
        if (File.Exists(path))
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            Img.Source = bmp;
        }
        else
        {
            Img.Source = null;
        }
        InfoText.Text = $"{card.Name} · {_index + 1}/{_items.Count}";
        Title = $"MediaWorks — {card.Name}";
    }

    private void SetZoom(double z)
    {
        _zoom = Math.Clamp(z, 0.05, 20);
        Zoom.ScaleX = Zoom.ScaleY = _zoom;
    }

    private void OnPrev(object s, RoutedEventArgs e) { if (_index > 0) { _index--; Load(); } }
    private void OnNext(object s, RoutedEventArgs e) { if (_index < _items.Count - 1) { _index++; Load(); } }
    private void OnZoomIn(object s, RoutedEventArgs e) => SetZoom(_zoom * 1.25);
    private void OnZoomOut(object s, RoutedEventArgs e) => SetZoom(_zoom / 1.25);
    private void OnZoomReset(object s, RoutedEventArgs e) => SetZoom(1);

    private void OnKey(object s, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Left: OnPrev(s, e); break;
            case Key.Right: OnNext(s, e); break;
            case Key.OemPlus: case Key.Add: OnZoomIn(s, e); break;
            case Key.OemMinus: case Key.Subtract: OnZoomOut(s, e); break;
            case Key.Home: _index = 0; Load(); break;
            case Key.End: _index = _items.Count - 1; Load(); break;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        SetZoom(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15));
        base.OnMouseWheel(e);
    }
}
