using System.Runtime.InteropServices;
using MediaWorks.Core.Entities;
using SkiaSharp;

namespace MediaWorks.Services.Thumbnails;

/// <summary>
/// Fallback de thumbnail via Windows Shell (IShellItemImageFactory): cobre vídeo,
/// PDF, fontes e qualquer formato com handler instalado — mesmo sem decodificador próprio.
/// Somente Windows; retorna null em outros SOs ou quando o shell não tem preview.
/// </summary>
public static class ShellThumbnailService
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        void GetImage(SIZE size, SIIGBF flags, out IntPtr phbm);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int cx; public int cy; }

    [Flags]
    private enum SIIGBF
    {
        SIIGBF_RESIZETOFIT = 0x00,
        SIIGBF_THUMBNAILONLY = 0x08,
        SIIGBF_ICONONLY = 0x04,
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        out IShellItemImageFactory ppv);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    private static readonly Guid IID_IShellItemImageFactory =
        new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    /// <summary>Pede thumbnail ao Windows e retorna JPEG (ou null).</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static byte[]? TryGetJpeg(string path, int size = ThumbnailService.MaxSide)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(path)) return null;
        IntPtr hbm = IntPtr.Zero;
        try
        {
            var hr = SHCreateItemFromParsingName(path, IntPtr.Zero,
                IID_IShellItemImageFactory, out var factory);
            if (hr != 0 || factory is null) return null;

            // Prefere thumbnail de cache do Explorer; cai para ícone grande
            try
            {
                factory.GetImage(new SIZE { cx = size, cy = size },
                    SIIGBF.SIIGBF_RESIZETOFIT | SIIGBF.SIIGBF_THUMBNAILONLY, out hbm);
            }
            catch (COMException)
            {
                factory.GetImage(new SIZE { cx = size, cy = size },
                    SIIGBF.SIIGBF_RESIZETOFIT | SIIGBF.SIIGBF_ICONONLY, out hbm);
            }
            if (hbm == IntPtr.Zero) return null;

            using var bmp = System.Drawing.Image.FromHbitmap(hbm);
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
            return ms.ToArray();
        }
        catch (Exception) { return null; }
        finally
        {
            if (hbm != IntPtr.Zero) DeleteObject(hbm);
        }
    }

    /// <summary>Gera thumbnail via shell e grava em <paramref name="file"/>.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static Thumbnail? ApplyShellThumbnail(FileItem file, string path,
        int size = ThumbnailService.MaxSide)
    {
        var jpeg = TryGetJpeg(path, size);
        if (jpeg is null) return null;

        var thumb = file.Thumbnail ?? new Thumbnail { FileItem = file };
        thumb.Data = jpeg;
        thumb.MimeType = "image/jpeg";
        thumb.CreatedUtc = DateTime.UtcNow;

        using var sk = SKBitmap.Decode(jpeg);
        if (sk is not null)
        {
            thumb.Width = sk.Width;
            thumb.Height = sk.Height;
            thumb.PHash = ThumbnailService.ComputeAHash(sk);
        }
        if (file.Thumbnail is null) file.Thumbnail = thumb;
        return thumb;
    }
}
