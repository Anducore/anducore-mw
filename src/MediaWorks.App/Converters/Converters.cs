using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaWorks.Core.Entities;

namespace MediaWorks.App.Converters;

/// <summary>byte[] (thumbnail do catálogo) → BitmapImage.</summary>
public class BytesToImageConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not byte[] bytes || bytes.Length == 0) return null;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = new MemoryStream(bytes);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

public class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
        => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

public class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
        => value is null ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>long bytes → "28,4 MB".</summary>
public class FileSizeConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        if (value is not long size) return "";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = size; var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return $"{v:0.#} {units[u]}";
    }
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>double → double × fator (ConverterParameter, padrão 1).</summary>
public class MultiplyConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
        => value is double d
            ? d * (double.TryParse(p as string,
                System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture,
                out var f) ? f : 1.0)
            : 0.0;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>double → GridLength proporcional (altura do thumb = largura × fator).</summary>
public class ThumbHeightConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
        => value is double d ? new GridLength(d * 0.74) : new GridLength(118);
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>string vazia/null → Collapsed.</summary>
public class EmptyToCollapsedConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
        => string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Color label XMP (red/yellow/green/blue/purple) → Brush (ou null).</summary>
public class ColorLabelToBrushConverter : IValueConverter
{
    public object? Convert(object value, Type t, object p, CultureInfo c)
        => (value as string)?.ToLowerInvariant() switch
        {
            "red" => new SolidColorBrush(Color.FromRgb(0xE7, 0x48, 0x56)),
            "yellow" => new SolidColorBrush(Color.FromRgb(0xFC, 0xC4, 0x3B)),
            "green" => new SolidColorBrush(Color.FromRgb(0x6C, 0xCB, 0x5F)),
            "blue" => new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)),
            "purple" => new SolidColorBrush(Color.FromRgb(0xB4, 0x6C, 0xF0)),
            _ => null
        };
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>int == 0 → Visible, senão Collapsed (estado vazio).</summary>
public class ZeroToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
        => value is 0 ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>TimeSpan? → "~2 min restantes" / "tempo indeterminado".</summary>
public class EtaConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        if (value is not TimeSpan eta) return "tempo indeterminado";
        if (eta.TotalHours >= 1) return $"~{(int)eta.TotalHours}h{eta.Minutes:D2} restantes";
        if (eta.TotalMinutes >= 1) return $"~{(int)eta.TotalMinutes} min restantes";
        return $"~{Math.Max(1, (int)eta.TotalSeconds)} s restantes";
    }
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>
/// Chip de filtro: [0]=FileKind? ativo, [1]=Tag do chip ("", "Image", ...).
/// For=Background → ChipBrush/AccentDimBrush; For=Foreground → Muted/Accent.
/// </summary>
public class ChipStateConverter : IMultiValueConverter
{
    public bool ForForeground { get; set; }

    public object Convert(object[] values, Type t, object p, CultureInfo c)
    {
        var kind = values.Length > 0 ? values[0] as FileKind? : null;
        var tag = values.Length > 1 ? values[1] as string : "";
        var active = kind is null ? string.IsNullOrEmpty(tag)
                                  : kind.Value.ToString() == tag;
        var key = ForForeground
            ? (active ? "AccentBrush" : "MutedBrush")
            : (active ? "AccentDimBrush" : "ChipBrush");
        return Application.Current.Resources[key];
    }

    public object[] ConvertBack(object v, Type[] t, object p, CultureInfo c)
        => [Binding.DoNothing, Binding.DoNothing];
}
