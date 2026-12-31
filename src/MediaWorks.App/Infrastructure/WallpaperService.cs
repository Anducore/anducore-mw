using System.IO;
using System.Runtime.InteropServices;

namespace MediaWorks.App.Infrastructure;

/// <summary>Define o papel de parede do Windows (SystemParametersInfo).</summary>
public static class WallpaperService
{
    private const int SPI_SETDESKWALLPAPER = 0x0014;
    private const int SPIF_UPDATEINIFILE = 0x01;
    private const int SPIF_SENDWININICHANGE = 0x02;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SystemParametersInfo(
        int uiAction, int uiParam, string pvParam, int fWinIni);

    public static bool Set(string imagePath)
        => SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, imagePath,
            SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE);
}
