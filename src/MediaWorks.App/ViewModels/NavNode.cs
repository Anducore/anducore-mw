using System.Collections.ObjectModel;
using MediaWorks.App.Infrastructure;

namespace MediaWorks.App.ViewModels;

/// <summary>Nó da árvore de navegação (volume, pasta, coleção do sistema).</summary>
public class NavNode : ObservableObject
{
    private bool _isExpanded;
    private bool _isSelected;

    public string Name { get; set; } = "";
    public string Icon { get; set; } = "📁";
    public long? Count { get; set; }

    /// <summary>FolderId no catálogo (quando o nó é uma pasta).</summary>
    public long? FolderId { get; set; }
    /// <summary>VolumeId no catálogo (quando o nó é um volume).</summary>
    public long? VolumeId { get; set; }
    /// <summary>GalleryId no catálogo (quando o nó é uma galeria).</summary>
    public long? GalleryId { get; set; }
    /// <summary>Caminho do filesystem (drive/pasta navegável, ainda não necessariamente catalogado).</summary>
    public string? FsPath { get; set; }
    /// <summary>Nó especial do sistema ("favorites").</summary>
    public string? Special { get; set; }
    /// <summary>Filhos ainda não carregados do banco.</summary>
    public bool IsLazy { get; set; }

    public ObservableCollection<NavNode> Children { get; } = new();

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    /// <summary>Nome acessível do item na árvore (UIA/leitores de tela).</summary>
    public override string ToString() => Name;
}
