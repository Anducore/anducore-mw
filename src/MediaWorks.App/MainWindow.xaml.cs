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
        DetailsCol.Width = new GridLength(SavedDetailsWidth());
        DataContextChanged += (_, _) =>
        {
            if (Vm is not null)
                Vm.InvertSelectionRequested += OnInvertSelection;
        };
    }

    private static double SavedDetailsWidth()
        => double.TryParse(Infrastructure.AppSettings.Get("detailsWidth"),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var w) && w >= 200 ? w : 300;

    private void OnDetailsSplitterDrag(object sender,
        System.Windows.Controls.Primitives.DragCompletedEventArgs e)
        => Infrastructure.AppSettings.Set("detailsWidth",
            DetailsCol.ActualWidth.ToString("F0",
                System.Globalization.CultureInfo.InvariantCulture));

    private void OnPreviewSizeChanged(object sender, SizeChangedEventArgs e)
        => Vm?.PreviewWidthChanged(PreviewBox.ActualWidth);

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

    // ---- Drag interno: cards do grid → pasta da árvore = mover ----
    private System.Windows.Point _dragStart;
    private bool _dragArmed;
    private const string DragFormat = "MW.FileIds";

    private void OnGridMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(FilesGrid);
        _dragArmed = true;
    }

    private void OnGridMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
            return;
        var pos = e.GetPosition(FilesGrid);
        if (Math.Abs(pos.X - _dragStart.X) < 6 && Math.Abs(pos.Y - _dragStart.Y) < 6)
            return;
        _dragArmed = false;
        var ids = FilesGrid.SelectedItems.Cast<FileCard>()
            .Select(c => c.Item.Id).ToArray();
        if (ids.Length == 0) return;
        DragDrop.DoDragDrop(FilesGrid, new DataObject(DragFormat, ids),
            DragDropEffects.Move);
    }

    private void OnNavDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DragFormat) &&
                    sender is TreeViewItem { DataContext: NavNode { FolderId: not null } }
            ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnNavDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (Vm is null || e.Data.GetData(DragFormat) is not long[] ids || ids.Length == 0)
            return;
        if (sender is not TreeViewItem { DataContext: NavNode { FolderId: { } folderId } })
            return;
        await Vm.MoveSelectedToFolderAsync(folderId);
    }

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
        DetailsCol.Width = visible ? new GridLength(SavedDetailsWidth()) : new GridLength(0);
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

    /// <summary>Rating rápido 0–5 pelas teclas numéricas com o grid em foco.</summary>
    private void OnGridKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (Vm is null || e.KeyboardDevice.Modifiers != System.Windows.Input.ModifierKeys.None)
            return;
        var rating = e.Key switch
        {
            System.Windows.Input.Key.D0 => 0, System.Windows.Input.Key.D1 => 1,
            System.Windows.Input.Key.D2 => 2, System.Windows.Input.Key.D3 => 3,
            System.Windows.Input.Key.D4 => 4, System.Windows.Input.Key.D5 => 5,
            System.Windows.Input.Key.NumPad0 => 0, System.Windows.Input.Key.NumPad1 => 1,
            System.Windows.Input.Key.NumPad2 => 2, System.Windows.Input.Key.NumPad3 => 3,
            System.Windows.Input.Key.NumPad4 => 4, System.Windows.Input.Key.NumPad5 => 5,
            _ => -1,
        };
        if (rating < 0 || FilesGrid.SelectedItems.Count == 0) return;
        Vm.SetRatingCommand.Execute(rating);
        e.Handled = true;
    }
}
