using SkiaSharp;

namespace MediaWorks.Services.Editing;

/// <summary>
/// Operações de pixel sobre SKBitmap compartilhadas por ImageEditService
/// (edição real em arquivo) e BatchEngine (preview sem tocar o disco).
/// </summary>
public static class BitmapOps
{
    public static SKBitmap? Decode(Stream s)
    {
        try
        {
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return SKBitmap.Decode(ms.ToArray());
        }
        catch { return null; }
    }

    public static SKBitmap Rotate(SKBitmap src, int degrees)
    {
        var (w, h) = degrees is 90 or 270 ? (src.Height, src.Width) : (src.Width, src.Height);
        var dst = new SKBitmap(w, h);
        using var canvas = new SKCanvas(dst);
        canvas.Translate(w / 2f, h / 2f);
        canvas.RotateDegrees(degrees);
        canvas.Translate(-src.Width / 2f, -src.Height / 2f);
        canvas.DrawBitmap(src, 0, 0);
        return dst;
    }

    /// <summary>Recorta clampado; null quando não há o que cortar.</summary>
    public static SKBitmap? Crop(SKBitmap src, int x, int y, int w, int h)
    {
        x = Math.Clamp(x, 0, src.Width - 1);
        y = Math.Clamp(y, 0, src.Height - 1);
        w = Math.Clamp(w, 1, src.Width - x);
        h = Math.Clamp(h, 1, src.Height - y);
        if (w == src.Width && h == src.Height) return null;
        var cropped = new SKBitmap(w, h);
        if (!src.ExtractSubset(cropped, new SKRectI(x, y, x + w, y + h)))
        { cropped.Dispose(); return null; }
        return cropped;
    }

    /// <summary>Redimensiona mantendo proporção; null quando já está no tamanho.</summary>
    public static SKBitmap? Resize(SKBitmap src, int? width, int? height)
    {
        var (w, h) = Fit(src.Width, src.Height, width, height);
        if (w == src.Width && h == src.Height) return null;
        return src.Resize(new SKImageInfo(w, h),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    /// <summary>Aplica filtro in-place; false quando o filtro é desconhecido.</summary>
    public static bool ApplyFilter(SKBitmap bmp, string filter)
    {
        var cm = filter switch
        {
            "grayscale" => SKColorFilter.CreateColorMatrix(new float[]
            {
                0.2126f,0.7152f,0.0722f,0,0,
                0.2126f,0.7152f,0.0722f,0,0,
                0.2126f,0.7152f,0.0722f,0,0,
                0,0,0,1,0,
            }),
            "sepia" => SKColorFilter.CreateColorMatrix(new float[]
            {
                0.393f,0.769f,0.189f,0,0,
                0.349f,0.686f,0.168f,0,0,
                0.272f,0.534f,0.131f,0,0,
                0,0,0,1,0,
            }),
            "invert" => SKColorFilter.CreateColorMatrix(new float[]
            {
                -1,0,0,0,255,
                0,-1,0,0,255,
                0,0,-1,0,255,
                0,0,0,1,0,
            }),
            // brilho/contraste em passos fixos (±32 / ×1.25)
            "brighten" => TranslateMatrix(32f),
            "darken" => TranslateMatrix(-32f),
            "contrastup" => ContrastMatrix(1.25f),
            "contrastdown" => ContrastMatrix(0.8f),
            _ => null,
        };
        if (cm is not null)
        {
            using (cm)
            {
                using var paint = new SKPaint { ColorFilter = cm };
                using var canvas = new SKCanvas(bmp);
                canvas.DrawPaint(paint);
            }
            return true;
        }
        if (filter is "sharpen" or "blur")
        {
            using var imf = filter == "sharpen"
                ? SKImageFilter.CreateMatrixConvolution(
                    new SKSizeI(3, 3), new float[]
                    { 0, -1, 0, -1, 5, -1, 0, -1, 0 },
                    gain: 1f, bias: 0f,
                    new SKPointI(1, 1), SKShaderTileMode.Clamp, false)
                : SKImageFilter.CreateBlur(2f, 2f);
            using var srcBmp = bmp.Copy();
            using var paint = new SKPaint { ImageFilter = imf };
            using var canvas = new SKCanvas(bmp);
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(srcBmp, 0, 0, paint);
            return true;
        }
        if (filter == "autolevels")
        {
            AutoLevels(bmp);
            return true;
        }
        return false;
    }

    /// <summary>Marca d'água de texto (canto inferior direito) in-place.</summary>
    public static void Watermark(SKBitmap bmp, string text, float opacity = 0.6f)
    {
        var alpha = (byte)(255 * Math.Clamp(opacity, 0f, 1f));
        var fontSize = Math.Max(14f, bmp.Height * 0.045f);
        var margin = bmp.Height * 0.025f;
        using var canvas = new SKCanvas(bmp);
        using var font = new SKFont(SKTypeface.Default, fontSize);
        var textW = font.MeasureText(text);
        var x = bmp.Width - textW - margin;
        var y = bmp.Height - margin;
        using var shadow = new SKPaint
        { Color = new SKColor(0, 0, 0, (byte)(alpha * 0.7f)), IsAntialias = true };
        using var paint = new SKPaint
        { Color = new SKColor(255, 255, 255, alpha), IsAntialias = true };
        canvas.DrawText(text, x + 1.5f, y + 1.5f, SKTextAlign.Left, font, shadow);
        canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
    }

    public static (int w, int h) Fit(int sw, int sh, int? w, int? h)
    {
        if (w is null && h is null) return (sw, sh);
        if (w is null) return (Math.Max(1, sw * h!.Value / sh), h!.Value);
        if (h is null) return (w.Value, Math.Max(1, sh * w.Value / sw));
        return (w.Value, h.Value);
    }

    /// <summary>Matriz de translação RGB (brilho).</summary>
    private static SKColorFilter TranslateMatrix(float t)
        => SKColorFilter.CreateColorMatrix(new float[]
        {
            1,0,0,0,t,  0,1,0,0,t,  0,0,1,0,t,  0,0,0,1,0,
        });

    /// <summary>Matriz de contraste (escala em torno de 128).</summary>
    private static SKColorFilter ContrastMatrix(float c)
    {
        var t = 128f * (1f - c);
        return SKColorFilter.CreateColorMatrix(new float[]
        {
            c,0,0,0,t,  0,c,0,0,t,  0,0,c,0,t,  0,0,0,1,0,
        });
    }

    /// <summary>Alongamento de histograma por canal (auto-levels).</summary>
    private static void AutoLevels(SKBitmap bmp)
    {
        var px = bmp.Pixels;
        byte minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0;
        foreach (var p in px)
        {
            if (p.Red < minR) minR = p.Red; if (p.Red > maxR) maxR = p.Red;
            if (p.Green < minG) minG = p.Green; if (p.Green > maxG) maxG = p.Green;
            if (p.Blue < minB) minB = p.Blue; if (p.Blue > maxB) maxB = p.Blue;
        }
        if (maxR <= minR && maxG <= minG && maxB <= minB) return; // imagem plana
        for (var i = 0; i < px.Length; i++)
        {
            var p = px[i];
            px[i] = new SKColor(
                Stretch(p.Red, minR, maxR), Stretch(p.Green, minG, maxG),
                Stretch(p.Blue, minB, maxB), p.Alpha);
        }
        bmp.Pixels = px;
        static byte Stretch(byte v, byte min, byte max)
            => max <= min ? v : (byte)Math.Clamp((v - min) * 255 / (max - min), 0, 255);
    }
}
