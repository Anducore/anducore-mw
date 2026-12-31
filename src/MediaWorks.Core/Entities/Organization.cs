namespace MediaWorks.Core.Entities;

/// <summary>Palavra-chave (pode ser hierárquica).</summary>
public class Keyword
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public long? ParentKeywordId { get; set; }
    public Keyword? Parent { get; set; }
    public ICollection<Keyword> Children { get; set; } = new List<Keyword>();
    public ICollection<FileKeyword> FileKeywords { get; set; } = new List<FileKeyword>();
}

/// <summary>Ligação arquivo ↔ keyword.</summary>
public class FileKeyword
{
    public long FileItemId { get; set; }
    public FileItem FileItem { get; set; } = null!;
    public long KeywordId { get; set; }
    public Keyword Keyword { get; set; } = null!;
}

/// <summary>Texto longo associado a um arquivo (legendas, notas).</summary>
public class Annotation
{
    public long Id { get; set; }
    public long FileItemId { get; set; }
    public FileItem FileItem { get; set; } = null!;
    public string Text { get; set; } = string.Empty;
    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Coleção nomeada de arquivos de qualquer pasta (equivalente a "Collection").</summary>
public class Gallery
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>Regra JSON (SmartGalleryRule) — se definida, membros são calculados.</summary>
    public string? RuleJson { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public ICollection<GalleryItem> Items { get; set; } = new List<GalleryItem>();
}

/// <summary>Regra de galeria inteligente (membros calculados dinamicamente).</summary>
public class SmartGalleryRule
{
    /// <summary>Tipo de arquivo (Image, Video…) ou null para todos.</summary>
    public FileKind? Kind { get; set; }
    /// <summary>Rating mínimo (0–5) ou null para qualquer.</summary>
    public byte? MinRating { get; set; }
    /// <summary>Color label exigido (red/green/…) ou null.</summary>
    public string? ColorLabel { get; set; }
    /// <summary>Keyword que o arquivo deve ter ou null.</summary>
    public string? Keyword { get; set; }
    /// <summary>Trecho que o nome deve conter ou null.</summary>
    public string? NameLike { get; set; }
}

/// <summary>Item de galeria com ordem manual.</summary>
public class GalleryItem
{
    public long Id { get; set; }
    public long GalleryId { get; set; }
    public Gallery Gallery { get; set; } = null!;
    public long FileItemId { get; set; }
    public FileItem FileItem { get; set; } = null!;
    public int SortOrder { get; set; }
}

/// <summary>Campo customizado definido pelo usuário no catálogo.</summary>
public class UserField
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? DataType { get; set; }
    public ICollection<FileFieldValue> Values { get; set; } = new List<FileFieldValue>();
}

/// <summary>Valor de um campo customizado para um arquivo.</summary>
public class FileFieldValue
{
    public long Id { get; set; }
    public long UserFieldId { get; set; }
    public UserField UserField { get; set; } = null!;
    public long FileItemId { get; set; }
    public FileItem FileItem { get; set; } = null!;
    public string? Value { get; set; }
}

/// <summary>Busca salva / found list persistida.</summary>
/// <summary>Critérios da busca avançada (serializado em SavedSearch.CriteriaJson).</summary>
public class SearchCriteria
{
    /// <summary>Termo livre: nome, keyword ou anotação contendo o texto.</summary>
    public string? Term { get; set; }
    /// <summary>Trecho que o nome do arquivo deve conter.</summary>
    public string? NameLike { get; set; }
    public FileKind? Kind { get; set; }
    public byte? MinRating { get; set; }
    public string? ColorLabel { get; set; }
    public sbyte? Flag { get; set; }
    /// <summary>Keyword exata que o arquivo deve ter.</summary>
    public string? Keyword { get; set; }
    public long? MinSize { get; set; }
    public long? MaxSize { get; set; }
    public DateTime? ModifiedFrom { get; set; }
    public DateTime? ModifiedTo { get; set; }
    /// <summary>Campo de usuário que deve conter o valor (par nome+valor).</summary>
    public string? FieldName { get; set; }
    public string? FieldValue { get; set; }
}

public class SavedSearch
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Critérios da busca em JSON (SearchCriteria).</summary>
    public string CriteriaJson { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}
