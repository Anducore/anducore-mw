using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MediaWorks.App.ViewModels;
using MediaWorks.Services;

namespace MediaWorks.App.Views;

/// <summary>Slideshow em tela cheia: avanço automático, HUD some com o mouse parado.</summary>
public partial class SlideshowWindow
{
    private readonly List<FileCard> _items;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _hudTimer;
    private int _index;
    private bool _playing = true;

    public SlideshowWindow(List<FileCard> items, int startIndex = 0, double seconds = 4)
    {
        _items = items;
        _index = Math.Clamp(startIndex, 0, items.Count - 1);
        InitializeComponent();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _timer.Tick += (_, _) => Advance(+1);
        _hudTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _hudTimer.Tick += (_, _) =>
        {
            Hud.Visibility = Visibility.Collapsed;
            Cursor = Cursors.None;
            _hudTimer.Stop();
        };

        Load();
        _timer.Start();
        _hudTimer.Start();
    }

    private void Load()
    {
        var card = _items[_index];
        var path = FileOpsService.AbsolutePath(card.Item);
        Img.Source = null;
        if (File.Exists(path))
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            Img.Source = bmp;
        }
        InfoText.Text = $"{card.Name} · {_index + 1}/{_items.Count}";
    }

    private void Advance(int delta)
    {
        _index = (_index + delta + _items.Count) % _items.Count;
        Load();
    }

    private void Toggle()
    {
        _playing = !_playing;
        if (_playing) _timer.Start(); else _timer.Stop();
        PlayBtn.Content = _playing ? "⏸" : "▶";
    }

    private void OnPrev(object s, RoutedEventArgs e) => Advance(-1);
    private void OnNext(object s, RoutedEventArgs e) => Advance(+1);
    private void OnToggle(object s, RoutedEventArgs e) => Toggle();
    private void OnClose(object s, RoutedEventArgs e) => Close();

    private void OnKey(object s, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Left: Advance(-1); break;
            case Key.Right: Advance(+1); break;
            case Key.Space: Toggle(); break;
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
