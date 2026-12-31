namespace MediaWorks.Core.Entities;

/// <summary>Pasta indexada dentro de um volume.</summary>
public class CatalogFolder
{
    public long Id { get; set; }
    public long VolumeId { get; set; }
    public CatalogVolume Volume { get; set; } = null!;
    public long? ParentFolderId { get; set; }
    public CatalogFolder? Parent { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Caminho completo relativo à raiz do volume.</summary>
    public string RelativePath { get; set; } = string.Empty;
    public DateTime? ModifiedUtc { get; set; }

    public ICollection<CatalogFolder> Children { get; set; } = new List<CatalogFolder>();
    public ICollection<FileItem> Files { get; set; } = new List<FileItem>();
}
