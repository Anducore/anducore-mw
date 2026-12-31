using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MediaWorks.App.Views;

/// <summary>
/// Pagina arquivos em grade (thumb + nome) para impressão/folha de contato.
/// </summary>
public sealed class ContactSheetPaginator : DocumentPaginator
{
    private readonly IReadOnlyList<(string Name, byte[]? Thumb)> _items;
    private readonly Size _pageSize;
    private const double Cell = 190;   // largura/altura da célula
    private const double Gap = 14;
    private const double Margin = 28;

    public ContactSheetPaginator(
        IReadOnlyList<(string Name, byte[]? Thumb)> items, Size pageSize)
    {
        _items = items;
        _pageSize = pageSize;
    }

    private int Cols => Math.Max(1,
        (int)((_pageSize.Width - 2 * Margin + Gap) / (Cell + Gap)));
    private int Rows => Math.Max(1,
        (int)((_pageSize.Height - 2 * Margin + Gap) / (Cell + Gap)));
    private int PerPage => Cols * Rows;

    public override int PageCount =>
        _items.Count == 0 ? 0 : (_items.Count + PerPage - 1) / PerPage;

    public override Size PageSize { get => _pageSize; set { /* fixo */ } }
    public override bool IsPageCountValid => true;
    public override IDocumentPaginatorSource? Source => null;

    public override DocumentPage GetPage(int pageNumber)
    {
        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();
        dc.DrawRectangle(Brushes.White, null,
            new Rect(0, 0, _pageSize.Width, _pageSize.Height));

        var start = pageNumber * PerPage;
        var captionH = 18.0;
        var typeface = new Typeface("Segoe UI");

        for (var i = 0; i < PerPage && start + i < _items.Count; i++)
        {
            var (name, thumb) = _items[start + i];
            var col = i % Cols;
            var row = i / Cols;
            var x = Margin + col * (Cell + Gap);
            var y = Margin + row * (Cell + Gap);
            var imgSize = Cell - captionH;

            BitmapSource? bmp = null;
            if (thumb is { Length: > 0 })
            {
                try
                {
                    bmp = BitmapFrame.Create(new MemoryStream(thumb),
                        BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    bmp.Freeze();
                }
                catch { bmp = null; }
            }

            if (bmp is not null)
            {
                var scale = Math.Min(imgSize / bmp.PixelWidth, imgSize / bmp.PixelHeight);
                var w = bmp.PixelWidth * Math.Min(1.0, scale);
                var h = bmp.PixelHeight * Math.Min(1.0, scale);
                dc.DrawImage(bmp, new Rect(
                    x + (imgSize - w) / 2, y + (imgSize - h) / 2, w, h));
            }
            else
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)),
                    null, new Rect(x, y, imgSize, imgSize));
            }

            var text = new FormattedText(name,
                System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, typeface, 10, Brushes.Black,
                VisualTreeHelper.GetDpi(visual).PixelsPerDip)
            {
                MaxTextWidth = Cell,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };
            dc.DrawText(text, new Point(x, y + imgSize + 2));
        }

        // rodapé
        var footer = new FormattedText(
            $"MediaWorks — página {pageNumber + 1}/{PageCount}",
            System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, typeface, 9, Brushes.Gray,
            VisualTreeHelper.GetDpi(visual).PixelsPerDip);
        dc.DrawText(footer,
            new Point(Margin, _pageSize.Height - Margin + 6));
        dc.Close();
        return new DocumentPage(visual, _pageSize,
            new Rect(_pageSize), new Rect(Margin / 2, Margin / 2,
                _pageSize.Width - Margin, _pageSize.Height - Margin));
    }
}
