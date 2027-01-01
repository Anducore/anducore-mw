using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MediaWorks.App.Controls;

/// <summary>
/// WrapPanel virtualizado (recycling) para o grid de thumbnails.
/// Assume itens de tamanho uniforme (o primeiro item define o tamanho do card),
/// o que vale para nossos FileCards.
/// </summary>
public class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
{
    private Size _childSize;
    private int _itemsPerRow = 1;
    private int _firstIndex = -1;
    private int _realizedCount;
    private Size _extent;
    private Size _viewport;
    private Point _offset;

    /// <summary>Largura do conteúdo do card (ThumbSize do VM). Ligar via binding —
    /// a geometria do card deriva dela: W=ext+12 (margens), H=ext×0.74+~53 (legenda+margens).</summary>
    public static readonly DependencyProperty ItemExtentProperty =
        DependencyProperty.Register(nameof(ItemExtent), typeof(double),
            typeof(VirtualizingWrapPanel),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure,
                (d, _) => ((VirtualizingWrapPanel)d).OnItemExtentChanged()));

    public double ItemExtent
    {
        get => (double)GetValue(ItemExtentProperty);
        set => SetValue(ItemExtentProperty, value);
    }

    /// <summary>Zoom mudou: descarta tamanho cacheado e força re-realização.</summary>
    private void OnItemExtentChanged()
    {
        _childSize = default;
        RemoveAll();
    }

    private ItemsControl? Owner => ItemsControl.GetItemsOwner(this);
    private int ItemCount => Owner?.Items.Count ?? 0;
    private int RowCount => _itemsPerRow > 0
        ? (int)Math.Ceiling(ItemCount / (double)_itemsPerRow) : 0;

    // ---------------- layout ----------------

    /// <summary>
    /// Tamanho uniforme do card derivado de ItemExtent (ThumbSize).
    /// Medir um item real não funciona: os bindings de AncestorType do template
    /// (Border.Width, altura da linha) só resolvem após o primeiro ciclo de layout,
    /// e o Image pede o tamanho natural do bitmap — DesiredSize sai gigante.
    /// </summary>
    private Size MeasureSample()
    {
        if (_childSize.Width > 0) return _childSize;
        var ext = ItemExtent > 0 ? ItemExtent : 160;
        _childSize = new Size(ext + 12, ext * 0.74 + 53);
        return _childSize;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _childSize = MeasureSample();
        var width = double.IsInfinity(availableSize.Width) ? _childSize.Width : availableSize.Width;
        _itemsPerRow = Math.Max(1, (int)(width / _childSize.Width));

        _extent = new Size(_itemsPerRow * _childSize.Width, RowCount * _childSize.Height);
        _viewport = new Size(width,
            double.IsInfinity(availableSize.Height) ? _extent.Height : availableSize.Height);
        ScrollOwner?.InvalidateScrollInfo();

        RealizeVisible();
        return _viewport;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            var idx = _firstIndex + i;
            var row = idx / _itemsPerRow;
            var col = idx % _itemsPerRow;
            child.Arrange(new Rect(
                col * _childSize.Width,
                row * _childSize.Height - _offset.Y,
                _childSize.Width, _childSize.Height));
        }
        return finalSize;
    }

    private void RealizeVisible()
    {
        if (_childSize.Height <= 0 || ItemCount == 0)
        {
            RemoveAll();
            return;
        }

        var firstRow = Math.Max(0, (int)(_offset.Y / _childSize.Height));
        var lastRow = Math.Min(RowCount - 1,
            (int)((_offset.Y + _viewport.Height - 1) / _childSize.Height));
        var first = firstRow * _itemsPerRow;
        var last = Math.Min(ItemCount - 1, (lastRow + 1) * _itemsPerRow - 1);
        if (last < first) { RemoveAll(); return; }

        if (first == _firstIndex && last - first + 1 == _realizedCount &&
            InternalChildren.Count == _realizedCount)
            return;

        // Desrealiza fora do intervalo e realiza o novo range
        RemoveAll();
        var gen = ItemContainerGenerator;
        var pos = gen.GeneratorPositionFromIndex(first);
        var generated = 0;
        using (gen.StartAt(pos, GeneratorDirection.Forward, true))
        {
            while (generated <= last - first)
            {
                if (gen.GenerateNext(out var newly) is not UIElement child) break;
                // No modo Recycling, containers reutilizados chegam com newly=false
                // e desanexados — é preciso re-adicioná-los aos filhos visuais.
                if (newly || !InternalChildren.Contains(child)) AddInternalChild(child);
                gen.PrepareItemContainer(child);
                child.Measure(_childSize);
                generated++;
            }
        }
        _firstIndex = first;
        _realizedCount = generated;
    }

    private void RemoveAll()
    {
        if (InternalChildren.Count > 0 && Owner is not null)
        {
            // Desrealiza no generator também — sem isso, containers removidos
            // voltam de GenerateNext com newly=false e nunca são re-adicionados.
            var gen = ItemContainerGenerator;
            if (_firstIndex >= 0 && ItemCount > 0)
            {
                var pos = gen.GeneratorPositionFromIndex(_firstIndex);
                if (pos.Index >= 0)
                    gen.Remove(pos, Math.Min(_realizedCount, InternalChildren.Count));
            }
            RemoveInternalChildRange(0, InternalChildren.Count);
        }
        _firstIndex = -1;
        _realizedCount = 0;
    }

    // ---------------- IScrollInfo (pixel) ----------------

    public ScrollViewer? ScrollOwner { get; set; }
    public bool CanVerticallyScroll { get; set; } = true;
    public bool CanHorizontallyScroll { get; set; }
    public double ExtentWidth => _extent.Width;
    public double ExtentHeight => _extent.Height;
    public double ViewportWidth => _viewport.Width;
    public double ViewportHeight => _viewport.Height;
    public double HorizontalOffset => _offset.X;
    public double VerticalOffset => _offset.Y;

    public void SetVerticalOffset(double offset)
    {
        offset = Math.Clamp(offset, 0, Math.Max(0, ExtentHeight - ViewportHeight));
        if (offset == _offset.Y) return;
        _offset.Y = offset;
        InvalidateMeasure();
        ScrollOwner?.InvalidateScrollInfo();
    }

    public void SetHorizontalOffset(double offset)
    {
        offset = Math.Clamp(offset, 0, Math.Max(0, ExtentWidth - ViewportWidth));
        if (offset == _offset.X) return;
        _offset.X = offset;
        InvalidateMeasure();
        ScrollOwner?.InvalidateScrollInfo();
    }

    public Rect MakeVisible(Visual visual, Rect rectangle) => rectangle;

    public void LineUp() => SetVerticalOffset(_offset.Y - _childSize.Height / 3);
    public void LineDown() => SetVerticalOffset(_offset.Y + _childSize.Height / 3);
    public void LineLeft() => SetHorizontalOffset(_offset.X - 16);
    public void LineRight() => SetHorizontalOffset(_offset.X + 16);
    public void PageUp() => SetVerticalOffset(_offset.Y - _viewport.Height);
    public void PageDown() => SetVerticalOffset(_offset.Y + _viewport.Height);
    public void PageLeft() => SetHorizontalOffset(_offset.X - _viewport.Width);
    public void PageRight() => SetHorizontalOffset(_offset.X + _viewport.Width);
    public void MouseWheelUp() => SetVerticalOffset(_offset.Y - _childSize.Height);
    public void MouseWheelDown() => SetVerticalOffset(_offset.Y + _childSize.Height);
    public void MouseWheelLeft() => SetHorizontalOffset(_offset.X - 48);
    public void MouseWheelRight() => SetHorizontalOffset(_offset.X + 48);
}
