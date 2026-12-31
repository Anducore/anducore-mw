using System.Windows;
using MediaWorks.Core.Entities;

namespace MediaWorks.App.Views;

public partial class GalleriesDialog
{
    public Gallery? SelectedGallery => List.SelectedItem as Gallery;
    public bool AddRequested { get; private set; }
    public bool OpenRequested { get; private set; }

    public GalleriesDialog(IEnumerable<Gallery> galleries, bool hasSelection)
    {
        InitializeComponent();
        List.ItemsSource = galleries;
        AddButton.IsEnabled = hasSelection;
    }

    private void OnNewClick(object sender, RoutedEventArgs e)
    {
        var dlg = new RenameDialog("", "Nova galeria", "Nome da galeria:", "Criar") { Owner = this };
        if (dlg.ShowDialog() == true && dlg.NewName.Length > 0)
        {
            NewGalleryName = dlg.NewName;
            DialogResult = true;
            Close();
        }
    }

    public string? NewGalleryName { get; private set; }

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (SelectedGallery is null) return;
        AddRequested = true;
        DialogResult = true;
        Close();
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (SelectedGallery is null) return;
        OpenRequested = true;
        DialogResult = true;
        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
