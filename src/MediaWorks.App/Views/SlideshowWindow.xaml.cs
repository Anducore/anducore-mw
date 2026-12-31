using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MediaWorks.App.ViewModels;
using MediaWorks.Core.Entities;
using MediaWorks.Services;

namespace MediaWorks.App.Views;

/// <summary>Slideshow em tela cheia: avanço automático, shuffle e HUD que some parado.</summary>
public partial class SlideshowWindow
{
    private readonly List<FileCard> _items;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _hudTimer;
    private int _index;
    private bool _playing = true;
    private bool _shuffle;
    private List<int>? _order;
    private int _orderPos;
    private double _seconds;
    private readonly Func<FileItem, Task<Stream?>>? _remoteLoader;

    public SlideshowWindow(List<FileCard> items, int startIndex = 0,
        double seconds = 4, bool shuffle = false,
        Func<FileItem, Task<Stream?>>? remoteLoader = null)
    {
        _items = items;
        _remoteLoader = remoteLoader;
        _index = Math.Clamp(startIndex, 0, items.Count - 1);
        _seconds = Math.Clamp(seconds, 1, 60);
        InitializeComponent();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_seconds) };
        _timer.Tick += (_, _) => Advance(+1);
        _hudTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _hudTimer.Tick += (_, _) =>
        {
            Hud.Visibility = Visibility.Collapsed;
            Cursor = Cursors.None;
            _hudTimer.Stop();
        };

        if (shuffle) EnableShuffle();
        UpdateHud();

        Load();
        _timer.Start();
        _hudTimer.Start();
    }

    private void EnableShuffle()
    {
        _order = Enumerable.Range(0, _items.Count).ToList();
        var rnd = new Random();
        for (var i = _order.Count - 1; i > 0; i--)
        {
            var j = rnd.Next(i + 1);
            (_order[i], _order[j]) = (_order[j], _order[i]);
        }
        _order.Remove(_index);
        _order.Insert(0, _index);
        _orderPos = 0;
        _shuffle = true;
    }

    private async void Load()
    {
        var card = _items[_index];
        var path = FileOpsService.AbsolutePath(card.Item);
        Img.Source = null;
        BitmapSource? bmp = null;
        try
        {
            if (File.Exists(path))
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.UriSource = new Uri(path);
                b.EndInit();
                bmp = b;
            }
            else if (_remoteLoader is not null)
            {
                await using var stream = await _remoteLoader(card.Item);
                if (stream is not null)
                {
                    var b = new BitmapImage();
                    b.BeginInit();
                    b.CacheOption = BitmapCacheOption.OnLoad;
                    b.StreamSource = stream;
                    b.EndInit();
                    bmp = b;
                }
            }
        }
        catch { /* formato que o WPF não decodifica — cai no thumbnail */ }
        if (bmp is null && card.ThumbnailData is { Length: > 0 } data)
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.StreamSource = new MemoryStream(data);
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.EndInit();
            bmp = b;
        }
        Img.Source = bmp;
        InfoText.Text = $"{card.Name} · {_index + 1}/{_items.Count}";
    }

    private void Advance(int delta)
    {
        if (_shuffle && _order is not null)
        {
            _orderPos = (_orderPos + delta + _order.Count) % _order.Count;
            _index = _order[_orderPos];
        }
        else
            _index = (_index + delta + _items.Count) % _items.Count;
        Load();
    }

    private void Toggle()
    {
        _playing = !_playing;
        if (_playing) _timer.Start(); else _timer.Stop();
        PlayBtn.Content = _playing ? "⏸" : "▶";
    }

    private void ToggleShuffle()
    {
        if (_shuffle) { _shuffle = false; _order = null; }
        else EnableShuffle();
        UpdateHud();
    }

    private void UpdateHud()
    {
        SecsText.Text = $"{_seconds:0}s";
        ShuffleBtn.Opacity = _shuffle ? 1.0 : 0.45;
    }

    private void OnPrev(object s, RoutedEventArgs e) => Advance(-1);
    private void OnNext(object s, RoutedEventArgs e) => Advance(+1);
    private void OnToggle(object s, RoutedEventArgs e) => Toggle();
    private void OnClose(object s, RoutedEventArgs e) => Close();
    private void OnShuffle(object s, RoutedEventArgs e) => ToggleShuffle();

    private void OnSlower(object s, RoutedEventArgs e)
    {
        _seconds = Math.Min(60, _seconds + 1);
        _timer.Interval = TimeSpan.FromSeconds(_seconds);
        UpdateHud();
    }

    private void OnFaster(object s, RoutedEventArgs e)
    {
        _seconds = Math.Max(1, _seconds - 1);
        _timer.Interval = TimeSpan.FromSeconds(_seconds);
        UpdateHud();
    }

    private void OnKey(object s, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Left: Advance(-1); break;
            case Key.Right: Advance(+1); break;
            case Key.Space: Toggle(); break;
            case Key.R: ToggleShuffle(); break;
            case Key.Add: case Key.OemPlus: OnFaster(s, e); break;
            case Key.Subtract: case Key.OemMinus: OnSlower(s, e); break;
        }
    }

    private void OnMouseMove(object s, MouseEventArgs e)
    {
        Hud.Visibility = Visibility.Visible;
        Cursor = Cursors.Arrow;
        _hudTimer.Stop();
        _hudTimer.Start();
    }
}
