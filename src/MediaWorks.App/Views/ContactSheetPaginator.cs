using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MediaWorks.App.Views;

/// <summary>
/// Pagina arquivos em grade (thumb + legenda) para impressão/folha de contato.
/// Layout configurável via <see cref="PrintOptions"/>: N colunas, legenda
/// (nenhuma/nome/nome+dims/nome+data), moldura, cabeçalho e rodapé.
/// </summary>
public sealed class ContactSheetPaginator : DocumentPaginator
{
    private readonly IReadOnlyList<(string Name, string? Sub, byte[]? Thumb)> _items;
    private readonly Size _pageSize;
    private readonly PrintOptions _opt;
    private readonly string _title;

    private const double Gap = 14;
    private const double Margin = 28;
    private const double HeaderH = 22;

    public ContactSheetPaginator(
        IReadOnlyList<(string Name, string? Sub, byte[]? Thumb)> items,
        Size pageSize, PrintOptions? options = null, string title = "")
    {
        _items = items;
        _pageSize = pageSize;
        _opt = options ?? new PrintOptions();
        _title = title;
    }

    private int Cols => Math.Max(1, _opt.Columns);
    private double Cell =>
        Math.Max(40, (_pageSize.Width - 2 * Margin - (Cols - 1) * Gap) / Cols);
    private double CaptionH =>
        _opt.Caption == "none" ? 0 : _opt.Caption == "name" ? 18 : 34;
    private double ContentTop => Margin + (_opt.Header ? HeaderH : 0);
    private int Rows => Math.Max(1,
        (int)((_pageSize.Height - ContentTop - Margin + Gap) / (Cell + Gap)));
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

        var typeface = new Typeface("Segoe UI");
        var dpi = VisualTreeHelper.GetDpi(visual).PixelsPerDip;
        var culture = System.Globalization.CultureInfo.CurrentUICulture;

        if (_opt.Header)
        {
            var header = new FormattedText(
                $"{_title} — {DateTime.Now:dd/MM/yyyy} — {_items.Count} itens",
                culture, FlowDirection.LeftToRight, typeface, 11,
                Brushes.Black, dpi);
            dc.DrawText(header, new Point(Margin, Margin - 4));
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)), 0.8),
                new Point(Margin, ContentTop - 6),
                new Point(_pageSize.Width - Margin, ContentTop - 6));
        }

        var start = pageNumber * PerPage;
        for (var i = 0; i < PerPage && start + i < _items.Count; i++)
        {
            var (name, sub, thumb) = _items[start + i];
            var col = i % Cols;
            var row = i / Cols;
            var x = Margin + col * (Cell + Gap);
            var y = ContentTop + row * (Cell + Gap);
            var imgSize = Cell - CaptionH;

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
                var rect = new Rect(
                    x + (imgSize - w) / 2, y + (imgSize - h) / 2, w, h);
                dc.DrawImage(bmp, rect);
                if (_opt.Frame)
                    dc.DrawRectangle(null,
                        new Pen(new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44)), 0.8),
                        rect);
            }
            else
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)),
                    null, new Rect(x, y, imgSize, imgSize));
            }

            if (_opt.Caption != "none")
            {
                var text = new FormattedText(name,
                    culture, FlowDirection.LeftToRight, typeface, 10,
                    Brushes.Black, dpi)
                {
                    MaxTextWidth = Cell,
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis
                };
                dc.DrawText(text, new Point(x, y + imgSize + 2));
                if (sub is not null)
                {
                    var subText = new FormattedText(sub,
                        culture, FlowDirection.LeftToRight, typeface, 9,
                        Brushes.Gray, dpi)
                    {
                        MaxTextWidth = Cell,
                        MaxLineCount = 1,
                        Trimming = TextTrimming.CharacterEllipsis
                    };
                    dc.DrawText(subText, new Point(x, y + imgSize + 16));
                }
            }
        }

        if (_opt.Footer)
        {
            var footer = new FormattedText(
                $"MediaWorks — página {pageNumber + 1}/{PageCount}",
                culture, FlowDirection.LeftToRight, typeface, 9,
                Brushes.Gray, dpi);
            dc.DrawText(footer,
                new Point(Margin, _pageSize.Height - Margin + 6));
        }
        dc.Close();
        return new DocumentPage(visual, _pageSize,
            new Rect(_pageSize), new Rect(Margin / 2, Margin / 2,
                _pageSize.Width - Margin, _pageSize.Height - Margin));
    }
}
