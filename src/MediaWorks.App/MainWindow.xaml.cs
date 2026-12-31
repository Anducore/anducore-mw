using System.Windows;
using System.Windows.Controls;
using MediaWorks.App.ViewModels;

namespace MediaWorks.App;

public partial class MainWindow
{
    private MainViewModel? Vm => DataContext as MainViewModel;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (Vm is not null)
                Vm.InvertSelectionRequested += OnInvertSelection;
        };
    }

    private void OnInvertSelection(object? sender, EventArgs e)
    {
        var all = FilesGrid.Items.Cast<FileCard>().ToHashSet();
        var selected = FilesGrid.SelectedItems.Cast<FileCard>().ToHashSet();
        FilesGrid.SelectedItems.Clear();
        foreach (var c in all.Except(selected))
            FilesGrid.SelectedItems.Add(c);
    }

    private void OnExitClick(object sender, RoutedEventArgs e) => Close();

    private async void OnNavSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is NavNode node && Vm is not null)
            await Vm.SelectNodeAsync(node);
    }

    private async void OnNavExpanded(object sender, RoutedEventArgs e)
    {
        if (sender is TreeViewItem { DataContext: NavNode node } && Vm is not null)
            await Vm.ExpandNodeAsync(node);
    }

    private void OnFilesSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is null) return;
        Vm.SelectedCount = FilesGrid.SelectedItems.Count;
        Vm.SelectedFiles = FilesGrid.SelectedItems.Cast<FileCard>().ToList();
    }

    private async void OnFileDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (FilesGrid.SelectedItem is not FileCard card || Vm is null) return;
        if (card.Item.Extension is "zip")
            await Vm.OpenZipTabAsync(card);
        else
            Vm.OpenViewerCommand.Execute(card);
    }

    private void OnSelectAllClick(object sender, RoutedEventArgs e)
        => FilesGrid.SelectAll();

    private void OnFilesDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnFilesDrop(object sender, DragEventArgs e)
    {
        if (Vm is null) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            await Vm.ImportDroppedAsync(paths);
    }

    private void DetailsPanelChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return; // dispara durante o load do XAML
        var visible = sender is MenuItem mi && mi.IsChecked;
        DetailsCol.Width = visible ? new GridLength(300) : new GridLength(0);
    }

    private void OnRatingMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } cm })
        {
            cm.PlacementTarget = (Button)sender;
            cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            cm.IsOpen = true;
        }
    }

    private void OnThemeMenuOpened(object sender, RoutedEventArgs e)
    {
        ThemeLightItem.IsChecked = Infrastructure.ThemeService.IsLight;
        ThemeDarkItem.IsChecked = !Infrastructure.ThemeService.IsLight;
    }

    private void OnThemeClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi)
            Infrastructure.ThemeService.Apply(mi.Tag as string == "light");
    }
}
