using SkiaSharp;

namespace MediaWorks.Services.Thumbnails;

/// <summary>
/// Renderizador 3D por software para thumbnails: STL (binário/ascii) e OBJ
/// (vértices + faces). Projeção isométrica, painter's algorithm, flat shading.
/// </summary>
public static class Model3DThumbnailService
{
    private readonly struct Vec3
    {
        public readonly float X, Y, Z;
        public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public Vec3 Cross(Vec3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public float Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;
        public Vec3 Normalized()
        {
            var l = MathF.Sqrt(X * X + Y * Y + Z * Z);
            return l > 1e-9f ? new Vec3(X / l, Y / l, Z / l) : this;
        }
    }

    /// <summary>Renderiza o modelo; retorna null se o formato não é suportado.</summary>
    public static SKBitmap? Render(string extension, byte[] bytes, int size)
    {
        var tris = extension switch
        {
            ".stl" => ParseStl(bytes),
            ".obj" => ParseObj(bytes),
            _ => null
        };
        if (tris is null || tris.Count == 0) return null;
        return Render(tris, size);
    }

    // ---------- STL ----------

    private static List<(Vec3 A, Vec3 B, Vec3 C)>? ParseStl(byte[] data)
    {
        // binário: 80B header + uint32 count + 50B por triângulo (bater tamanho)
        if (data.Length >= 84 &&
            84 + 50L * BitConverter.ToUInt32(data, 80) == data.Length)
            return ParseStlBinary(data);
        if (data.Length >= 5 &&
            data[0] == 's' && data[1] == 'o' && data[2] == 'l' && data[3] == 'i' && data[4] == 'd')
            return ParseStlAscii(data);
        return ParseStlBinary(data); // última tentativa (falha rápido se inválido)
    }

    private static List<(Vec3, Vec3, Vec3)>? ParseStlBinary(byte[] d)
    {
        if (d.Length < 84) return null;
        var count = BitConverter.ToUInt32(d, 80);
        if (84 + 50L * count > d.Length || count > 5_000_000) return null;
        var tris = new List<(Vec3, Vec3, Vec3)>((int)Math.Min(count, 200_000));
        for (uint i = 0; i < count && i < 200_000; i++)
        {
            var o = 84 + 50 * i;
            // 12 floats após a normal: v1 v2 v3
            var v1 = ReadVec(d, o + 12);
            var v2 = ReadVec(d, o + 24);
            var v3 = ReadVec(d, o + 36);
            tris.Add((v1, v2, v3));
        }
        return tris;
    }

    private static Vec3 ReadVec(byte[] d, long o) => new(
        BitConverter.ToSingle(d, (int)o),
        BitConverter.ToSingle(d, (int)o + 4),
        BitConverter.ToSingle(d, (int)o + 8));

    private static List<(Vec3, Vec3, Vec3)>? ParseStlAscii(byte[] data)
    {
        var text = System.Text.Encoding.ASCII.GetString(data);
        var tris = new List<(Vec3, Vec3, Vec3)>();
        var verts = new List<Vec3>(3);
        foreach (var raw in text.Split('\n'))
        {
            var parts = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4 && parts[0] == "vertex")
            {
                if (float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var x) &&
                    float.TryParse(parts[2], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var y) &&
                    float.TryParse(parts[3], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var z))
                    verts.Add(new Vec3(x, y, z));
                if (verts.Count == 3)
                {
                    tris.Add((verts[0], verts[1], verts[2]));
                    verts.Clear();
                    if (tris.Count >= 200_000) break;
                }
            }
        }
        return tris.Count > 0 ? tris : null;
    }

    // ---------- OBJ ----------

    private static List<(Vec3, Vec3, Vec3)>? ParseObj(byte[] data)
    {
        var verts = new List<Vec3>();
        var tris = new List<(Vec3, Vec3, Vec3)>();
        var ic = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var raw in System.Text.Encoding.UTF8.GetString(data).Split('\n'))
        {
            var parts = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 4 && parts[0] == "v")
            {
                if (float.TryParse(parts[1], System.Globalization.NumberStyles.Float, ic, out var x) &&
                    float.TryParse(parts[2], System.Globalization.NumberStyles.Float, ic, out var y) &&
                    float.TryParse(parts[3], System.Globalization.NumberStyles.Float, ic, out var z))
                    verts.Add(new Vec3(x, y, z));
            }
            else if (parts.Length >= 4 && parts[0] == "f")
            {
                var idx = new List<int>(parts.Length - 1);
                for (var i = 1; i < parts.Length; i++)
                {
                    var tok = parts[i].Split('/')[0];
                    if (int.TryParse(tok, out var n))
                    {
                        var vi = n < 0 ? verts.Count + n : n - 1;
                        if (vi >= 0 && vi < verts.Count) idx.Add(vi);
                    }
                }
                // triangula polígonos em leque
                for (var i = 2; i < idx.Count; i++)
                    tris.Add((verts[idx[0]], verts[idx[i - 1]], verts[idx[i]]));
                if (tris.Count >= 200_000) break;
            }
        }
        return tris.Count > 0 ? tris : null;
    }

    // ---------- render ----------

    private static SKBitmap Render(List<(Vec3 A, Vec3 B, Vec3 C)> tris, int size)
    {
        // bounding box → normaliza em [-1,1]
        var min = new Vec3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vec3(float.MinValue, float.MinValue, float.MinValue);
        void Acc(Vec3 v)
        {
            min = new Vec3(Math.Min(min.X, v.X), Math.Min(min.Y, v.Y), Math.Min(min.Z, v.Z));
            max = new Vec3(Math.Max(max.X, v.X), Math.Max(max.Y, v.Y), Math.Max(max.Z, v.Z));
        }
        foreach (var (a, b, c) in tris) { Acc(a); Acc(b); Acc(c); }
        var center = new Vec3((min.X + max.X) / 2, (min.Y + max.Y) / 2, (min.Z + max.Z) / 2);
        var extent = Math.Max(max.X - min.X, Math.Max(max.Y - min.Y, max.Z - min.Z));
        if (extent < 1e-9f) extent = 1;

        // câmera isométrica: forward = normalize(-1,-1,-1)
        var fwd = new Vec3(-1, -1, -1).Normalized();
        var right = new Vec3(0, 1, 0).Cross(fwd).Normalized();      // up × fwd
        var up = fwd.Cross(right);

        var bmp = new SKBitmap(size, size);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(new SKColor(0x1B, 0x1B, 0x1B));
        var light = new Vec3(-0.5f, 0.8f, -0.4f).Normalized();
        var scale = size * 0.42f / extent;
        var cx = size / 2f;
        var cy = size / 2f;

        // projeta + ordena por profundidade (painter)
        var proj = new (SKPoint P0, SKPoint P1, SKPoint P2, float Depth, SKColor Color)[tris.Count];
        for (var i = 0; i < tris.Count; i++)
        {
            var (a, b, c) = tris[i];
            SKPoint Proj(Vec3 v)
            {
                var rel = v - center;
                var px = rel.Dot(right) * scale + cx;
                var py = -rel.Dot(up) * scale + cy;
                return new SKPoint(px, py);
            }
            var depth = (a - center).Dot(fwd) + (b - center).Dot(fwd) + (c - center).Dot(fwd);
            var n = (b - a).Cross(c - a).Normalized();
            var shade = Math.Clamp(n.Dot(light), 0f, 1f);
            var g = (byte)(0x50 + 0xA0 * shade);
            proj[i] = (Proj(a), Proj(b), Proj(c), depth,
                new SKColor((byte)(g * 0.55f), (byte)(g * 0.75f), g)); // tom azulado
        }
        Array.Sort(proj, (x, y) => x.Depth.CompareTo(y.Depth)); // longe → perto

        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var path = new SKPath();
        foreach (var (p0, p1, p2, _, color) in proj)
        {
            paint.Color = color;
            path.Reset();
            path.MoveTo(p0); path.LineTo(p1); path.LineTo(p2); path.Close();
            canvas.DrawPath(path, paint);
        }
        canvas.Flush();
        return bmp;
    }
}
