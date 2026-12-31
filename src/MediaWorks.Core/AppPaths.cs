namespace MediaWorks.Core;

/// <summary>
/// Diretório de dados do app (settings, segredos). Modo portátil: se existir
/// o marcador "MediaWorks.portable" junto ao executável (ou a variável
/// MEDIAWORKS_PORTABLE=1), usa <exe>\Data; senão %LOCALAPPDATA%\MediaWorks.
/// </summary>
public static class AppPaths
{
    private static readonly Lazy<string> _dataDir = new(Resolve);

    public static string DataDir => _dataDir.Value;

    public const string PortableMarker = "MediaWorks.portable";

    private static string Resolve()
    {
        var baseDir = AppContext.BaseDirectory;
        var portable =
            File.Exists(Path.Combine(baseDir, PortableMarker)) ||
            Environment.GetEnvironmentVariable("MEDIAWORKS_PORTABLE") == "1";
        return portable
            ? Path.Combine(baseDir, "Data")
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MediaWorks");
    }
}
