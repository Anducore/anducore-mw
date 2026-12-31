using System.Collections.ObjectModel;
using MediaWorks.App.Infrastructure;
using MediaWorks.Core.Entities;

namespace MediaWorks.App.ViewModels;

/// <summary>Aba do grid: pasta, busca ou galeria aberta.</summary>
public class TabViewModel : ObservableObject
{
    private bool _isActive;
    private FileKind? _kindFilter;

    public string Title { get; set; } = "";
    public long? FolderId { get; set; }
    public long? GalleryId { get; set; }

    /// <summary>Todos os cards carregados (fonte do filtro).</summary>
    public List<FileCard> AllFiles { get; } = new();

    /// <summary>Cards exibidos (após filtro por tipo).</summary>
    public ObservableCollection<FileCard> Files { get; } = new();

    public FileKind? KindFilter
    {
        get => _kindFilter;
        set
        {
            if (Set(ref _kindFilter, value)) ApplyFilter();
        }
    }

    /// <summary>Adiciona um arquivo (fonte) e o card na view se passar no filtro.</summary>
    public void AddFile(FileItem item)
    {
        var card = new FileCard { Item = item };
        AllFiles.Add(card);
        if (Passes(card)) Files.Add(card);
    }

    private bool Passes(FileCard c)
        => _kindFilter is null || c.Item.Kind == _kindFilter;

    /// <summary>Reconstrói a view a partir de AllFiles + filtro corrente.</summary>
    public void ApplyFilter()
    {
        Files.Clear();
        foreach (var c in AllFiles)
            if (Passes(c)) Files.Add(c);
    }

    /// <summary>Recarrega do zero (substitui fonte e view).</summary>
    public void SetFiles(IEnumerable<FileItem> items)
    {
        AllFiles.Clear();
        Files.Clear();
        foreach (var f in items) AddFile(f);
    }

    public bool IsActive
    {
        get => _isActive;
        set => Set(ref _isActive, value);
    }
}
