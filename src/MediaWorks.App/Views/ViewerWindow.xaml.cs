using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using MediaWorks.App.ViewModels;
using MediaWorks.Core.Entities;
using MediaWorks.Services;

namespace MediaWorks.App.Views;

/// <summary>Visualizador de imagem: zoom (rodinha), pan, navegação ←/→, Esc fecha.</summary>
public partial class ViewerWindow
{
    private readonly List<FileCard> _items;
    private readonly Func<FileItem, Task<Stream?>>? _remoteLoader;
    private readonly Func<FileItem, int, int, int, int, Task<bool>>? _cropper;
    private int _index;
    private double _zoom = 1.0;
    private bool _cropMode;
    private Point _cropStart;

    public ViewerWindow(List<FileCard> items, int startIndex,
        Func<FileItem, Task<Stream?>>? remoteLoader = null,
        Func<FileItem, int, int, int, int, Task<bool>>? cropper = null)
    {
        _items = items;
        _index = startIndex;
        _remoteLoader = remoteLoader;
        _cropper = cropper;
        InitializeComponent();
        if (cropper is null) CropBtn.Visibility = Visibility.Collapsed;
        Load();
    }

    private bool _fit = true;

    private async void Load()
    {
        var card = _items[_index];
        var path = FileOpsService.AbsolutePath(card.Item);
        Img.Source = null;
        if (File.Exists(path))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
                Img.Source = bmp;
            }
            catch
            {
                // formato sem codec WIC (AVIF/HEIC/RAW…) — usa o thumb do catálogo
                Img.Source = ThumbAsImage(card);
            }
        }
        else if (_remoteLoader is not null)
        {
            // volume remoto (FTP/SFTP): baixa via provider; fallback no thumbnail
            try
            {
                await using var stream = await _remoteLoader(card.Item);
                if (stream is not null)
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = stream;
                    bmp.EndInit();
                    Img.Source = bmp;
                }
                else Img.Source = ThumbAsImage(card);
            }
            catch { Img.Source = ThumbAsImage(card); }
        }
        else
        {
            Img.Source = ThumbAsImage(card);
        }
        InfoText.Text = Img.Source is null
            ? $"{card.Name} · {_index + 1}/{_items.Count} · sem prévia"
            : $"{card.Name} · {_index + 1}/{_items.Count}";
        Title = $"MediaWorks — {card.Name}";
        _ = Dispatcher.InvokeAsync(ApplyFit, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static BitmapSource? ThumbAsImage(FileCard card)
    {
        var data = card.Item.Thumbnail?.Data;
        if (data is not { Length: > 0 }) return null;
        try
        {
            return BitmapFrame.Create(new MemoryStream(data),
                BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
        catch { return null; }
    }

    /// <summary>Ajusta a imagem à janela (se "fit" estiver ativo).</summary>
    private void ApplyFit()
    {
        if (!_fit || Img.Source is not BitmapSource src) return;
        var vw = Scroller.ViewportWidth;
        var vh = Scroller.ViewportHeight;
        if (vw <= 0 || vh <= 0 || src.PixelWidth <= 0) return;
        SetZoom(Math.Min(vw / src.PixelWidth, vh / src.PixelHeight));
    }

    private void OnFitClick(object s, RoutedEventArgs e)
    {
        _fit = true;
        ApplyFit();
    }

    private void SetZoom(double z)
    {
        _zoom = Math.Clamp(z, 0.05, 20);
        Zoom.ScaleX = Zoom.ScaleY = _zoom;
    }

    private void OnPrev(object s, RoutedEventArgs e) { if (_index > 0) { _index--; Load(); } }
    private void OnNext(object s, RoutedEventArgs e) { if (_index < _items.Count - 1) { _index++; Load(); } }
    private void OnZoomIn(object s, RoutedEventArgs e) { _fit = false; SetZoom(_zoom * 1.25); }
    private void OnZoomOut(object s, RoutedEventArgs e) { _fit = false; SetZoom(_zoom / 1.25); }
    private void OnZoomReset(object s, RoutedEventArgs e) { _fit = false; SetZoom(1); }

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
        _fit = false;
        SetZoom(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15));
        base.OnMouseWheel(e);
    }

    // ---------- recorte ----------
    private void OnCropToggle(object s, RoutedEventArgs e)
    {
        _cropMode = !_cropMode;
        CropLayer.IsHitTestVisible = _cropMode;
        CropRect.Visibility = Visibility.Collapsed;
        CropApplyBtn.Visibility = _cropMode ? Visibility.Visible : Visibility.Collapsed;
        CropCancelBtn.Visibility = _cropMode ? Visibility.Visible : Visibility.Collapsed;
        Cursor = _cropMode ? Cursors.Cross : Cursors.Arrow;
    }

    private void OnCropDown(object s, MouseButtonEventArgs e)
    {
        _cropStart = e.GetPosition(CropLayer);
        Canvas.SetLeft(CropRect, _cropStart.X);
        Canvas.SetTop(CropRect, _cropStart.Y);
        CropRect.Width = CropRect.Height = 0;
        CropRect.Visibility = Visibility.Visible;
        CropLayer.CaptureMouse();
    }

    private void OnCropMove(object s, MouseEventArgs e)
    {
        if (CropRect.Visibility != Visibility.Visible ||
            !CropLayer.IsMouseCaptured) return;
        var p = e.GetPosition(CropLayer);
        Canvas.SetLeft(CropRect, Math.Min(p.X, _cropStart.X));
        Canvas.SetTop(CropRect, Math.Min(p.Y, _cropStart.Y));
        CropRect.Width = Math.Abs(p.X - _cropStart.X);
        CropRect.Height = Math.Abs(p.Y - _cropStart.Y);
    }

    private void OnCropUp(object s, MouseButtonEventArgs e)
        => CropLayer.ReleaseMouseCapture();

    private async void OnCropApply(object s, RoutedEventArgs e)
    {
        if (_cropper is null || CropRect.Visibility != Visibility.Visible ||
            Img.Source is not BitmapSource src) return;
        // coords do Canvas (pixels exibidos sem zoom) → pixels da imagem
        var scaleX = src.PixelWidth / Img.ActualWidth;
        var scaleY = src.PixelHeight / Img.ActualHeight;
        var x = (int)(Canvas.GetLeft(CropRect) * scaleX);
        var y = (int)(Canvas.GetTop(CropRect) * scaleY);
        var w = Math.Max(1, (int)(CropRect.Width * scaleX));
        var h = Math.Max(1, (int)(CropRect.Height * scaleY));
        CropApplyBtn.IsEnabled = false;
        var ok = await _cropper(_items[_index].Item, x, y, w, h);
        CropApplyBtn.IsEnabled = true;
        if (ok) { OnCropToggle(s, e); Load(); }
        else InfoText.Text += "  (crop falhou — arquivo somente leitura?)";
    }
}
