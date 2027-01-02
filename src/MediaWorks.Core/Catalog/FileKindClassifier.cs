using MediaWorks.Core.Entities;

namespace MediaWorks.Core.Catalog;

/// <summary>Classifica arquivos em <see cref="FileKind"/> pela extensão.</summary>
public static class FileKindClassifier
{
    private static readonly string[] ImageExts =
    {
        ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".gif", ".bmp", ".dib", ".tif", ".tiff",
        ".webp", ".avif", ".heic", ".heif", ".jxl", ".jp2", ".j2k", ".jpf", ".jpx",
        ".tga", ".pcx", ".ico", ".cur", ".dds", ".psd", ".xcf", ".pnm", ".pgm", ".ppm", ".qoi"
    };

    private static readonly HashSet<string> Image = new(ImageExts, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] RawExts =
    {
        ".cr2", ".cr3", ".crw", ".nef", ".nrw", ".orf", ".rw2", ".arw", ".srf", ".sr2",
        ".dng", ".pef", ".raf", ".mrw", ".mdc", ".dcr", ".kdc", ".erf", ".x3f", ".rwl",
        ".iiq", ".3fr", ".fff", ".mef", ".mos", ".srw"
    };

    private static readonly HashSet<string> Raw = new(RawExts, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] VideoExts =
    {
        ".mp4", ".m4v", ".mkv", ".webm", ".mov", ".qt", ".avi", ".wmv", ".mpg", ".mpeg",
        ".m2v", ".m2ts", ".mts", ".ts", ".vob", ".flv", ".f4v", ".3gp", ".3g2", ".asf",
        ".rm", ".rmvb", ".ogv", ".mxf", ".divx"
    };

    private static readonly HashSet<string> Video = new(VideoExts, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] AudioExts =
    {
        ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".oga", ".wma", ".aiff", ".aif",
        ".opus", ".mid", ".midi", ".ape", ".wv"
    };

    private static readonly HashSet<string> Audio = new(AudioExts, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] FontExts =
    {
        ".ttf", ".otf", ".ttc", ".otc", ".woff", ".woff2", ".fon", ".fnt", ".pfb", ".pfm"
    };

    private static readonly HashSet<string> Font = new(FontExts, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] VectorExts =
    {
        ".svg", ".svgz", ".wmf", ".emf", ".eps", ".ai", ".cdr", ".dxf", ".sketch"
    };

    private static readonly HashSet<string> Vector = new(VectorExts, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] Model3DExts =
    {
        ".obj", ".stl", ".fbx", ".gltf", ".glb", ".3mf", ".ply", ".step", ".stp",
        ".iges", ".igs", ".dae", ".blend", ".3ds", ".usd", ".usda", ".usdz", ".x3d"
    };

    private static readonly HashSet<string> Model3D = new(Model3DExts, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] DocumentExts =
    {
        ".pdf", ".txt", ".md", ".rtf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
        ".odt", ".ods", ".odp", ".csv", ".epub"
    };

    private static readonly HashSet<string> Document = new(DocumentExts, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] ArchiveExts =
    {
        ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".cab", ".iso"
    };

    private static readonly HashSet<string> Archive = new(ArchiveExts, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Extensões suportadas por kind, na ordem declarada — usado pela tela
    /// de Formatos (Opções) para habilitar/desabilitar o que catalogar.
    /// </summary>
    public static IReadOnlyDictionary<FileKind, IReadOnlyList<string>> ExtensionsByKind { get; }
        = new Dictionary<FileKind, IReadOnlyList<string>>
        {
            [FileKind.Image] = ImageExts,
            [FileKind.Raw] = RawExts,
            [FileKind.Video] = VideoExts,
            [FileKind.Audio] = AudioExts,
            [FileKind.Font] = FontExts,
            [FileKind.Vector] = VectorExts,
            [FileKind.Model3D] = Model3DExts,
            [FileKind.Document] = DocumentExts,
            [FileKind.Archive] = ArchiveExts,
        };

    public static FileKind Classify(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrEmpty(ext)) return FileKind.Other;
        if (Raw.Contains(ext)) return FileKind.Raw;
        if (Image.Contains(ext)) return FileKind.Image;
        if (Video.Contains(ext)) return FileKind.Video;
        if (Audio.Contains(ext)) return FileKind.Audio;
        if (Font.Contains(ext)) return FileKind.Font;
        if (Vector.Contains(ext)) return FileKind.Vector;
        if (Model3D.Contains(ext)) return FileKind.Model3D;
        if (Document.Contains(ext)) return FileKind.Document;
        if (Archive.Contains(ext)) return FileKind.Archive;
        return FileKind.Other;
    }
}
