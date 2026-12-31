namespace MediaWorks.Core.Entities;

/// <summary>Tipo de volume catalogado.</summary>
public enum VolumeKind
{
    Local = 0,
    Removable,
    Offline,
    OneDrive,
    GoogleDrive,
    SharePoint,
    Ftp,
    Sftp,
    WebDav,
    S3,
    Network
}

/// <summary>
/// Um volume catalogado: disco local, removível/offline ou endpoint remoto/nuvem.
/// </summary>
public class CatalogVolume
{
    public long Id { get; set; }
    public VolumeKind Kind { get; set; }
    public string Label { get; set; } = string.Empty;
    /// <summary>Serial do disco ou endpoint/ID remoto — identifica o volume mesmo offline.</summary>
    public string SerialOrEndpoint { get; set; } = string.Empty;
    /// <summary>Caminho raiz de montagem (ex.: C:\, \\nas\fotos, onedrive:/fotos).</summary>
    public string RootPath { get; set; } = string.Empty;
    /// <summary>Referência a credencial guardada no cofre do app (nunca o segredo em si).</summary>
    public string? CredentialRef { get; set; }
    public bool IsOnline { get; set; } = true;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastScanUtc { get; set; }

    public ICollection<CatalogFolder> Folders { get; set; } = new List<CatalogFolder>();
}
