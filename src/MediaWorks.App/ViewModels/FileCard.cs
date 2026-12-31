using MediaWorks.App.Infrastructure;
using MediaWorks.Core.Entities;

namespace MediaWorks.App.ViewModels;

/// <summary>Card de arquivo no grid de thumbnails.</summary>
public class FileCard : ObservableObject
{
    private bool _isSelected;

    public required FileItem Item { get; init; }

    public string Name => Item.Name;
    public string KindBadge => Item.Kind switch
    {
        FileKind.Raw => "RAW",
        FileKind.Model3D => "3D",
        FileKind.Font => "FONT",
        _ => Item.Extension.ToUpperInvariant()
    };
    public string Rating => Item.Rating > 0
        ? new string('★', Item.Rating) + new string('☆', 5 - Item.Rating)
        : "";
    public byte[]? ThumbnailData => Item.Thumbnail?.Data;
    public string VolumeName => Item.Folder?.Volume?.Label ?? "";
    public string Dimensions => Item.Width is not null ? $"{Item.Width} × {Item.Height}" : "";

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}
