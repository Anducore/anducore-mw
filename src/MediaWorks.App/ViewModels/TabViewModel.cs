using System.Collections.ObjectModel;
using MediaWorks.App.Infrastructure;

namespace MediaWorks.App.ViewModels;

/// <summary>Aba do grid: pasta, busca ou galeria aberta.</summary>
public class TabViewModel : ObservableObject
{
    private bool _isActive;

    public string Title { get; set; } = "";
    public long? FolderId { get; set; }
    public long? GalleryId { get; set; }
    public ObservableCollection<FileCard> Files { get; } = new();

    public bool IsActive
    {
        get => _isActive;
        set => Set(ref _isActive, value);
    }
}
