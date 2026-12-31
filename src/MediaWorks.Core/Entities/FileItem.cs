namespace MediaWorks.Core.Entities;

/// <summary>Categoria de mídia do arquivo.</summary>
public enum FileKind
{
    Other = 0,
    Image,
    Raw,
    Video,
    Audio,
    Font,
    Vector,
    Model3D,
    Document,
    Archive
}

/// <summary>Registro de um arquivo no catálogo.</summary>
public class FileItem
{
    public long Id { get; set; }
    public long FolderId { get; set; }
    public CatalogFolder Folder { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public FileKind Kind { get; set; }
    public long Size { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime ModifiedUtc { get; set; }
    /// <summary>Dimensões (imagens/vídeo) quando conhecidas.</summary>
    public int? Width { get; set; }
    public int? Height { get; set; }
    /// <summary>Hash parcial do conteúdo para detectar arquivo movido/renomeado.</summary>
    public string? ContentHash { get; set; }
    /// <summary>Rating 0–5 (XMP-compatible).</summary>
    public byte Rating { get; set; }
    /// <summary>Color label (XMP-compatible): none/red/yellow/green/blue/purple.</summary>
    public string? ColorLabel { get; set; }
    /// <summary>Flag pick/reject.</summary>
    public sbyte Flag { get; set; }
    /// <summary>Metadados extraídos (EXIF/IPTC/XMP) em JSON.</summary>
    public string? MetadataJson { get; set; }
    /// <summary>Embedding de IA (JSON de floats) — busca semântica. Só com IA ativa.</summary>
    public string? EmbeddingJson { get; set; }

    public Thumbnail? Thumbnail { get; set; }
    public Annotation? Annotation { get; set; }
    public ICollection<FileKeyword> FileKeywords { get; set; } = new List<FileKeyword>();
    public ICollection<GalleryItem> GalleryItems { get; set; } = new List<GalleryItem>();
    public ICollection<FileFieldValue> FieldValues { get; set; } = new List<FileFieldValue>();
}

/// <summary>Thumbnail gerado e armazenado no catálogo.</summary>
public class Thumbnail
{
    public long Id { get; set; }
    public long FileItemId { get; set; }
    public FileItem FileItem { get; set; } = null!;
    public int Width { get; set; }
    public int Height { get; set; }
    public string MimeType { get; set; } = "image/jpeg";
    public byte[] Data { get; set; } = Array.Empty<byte>();
    /// <summary>Perceptual hash para busca de duplicatas/similares.</summary>
    public ulong? PHash { get; set; }
    /// <summary>Cor média do thumbnail empacotada em 0xRRGGBB (busca por cor).</summary>
    public int? AvgColor { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}
