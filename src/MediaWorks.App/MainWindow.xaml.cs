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
        if (Vm is not null)
            Vm.SelectedCount = FilesGrid.SelectedItems.Count;
    }

    private void OnSelectAllClick(object sender, RoutedEventArgs e)
        => FilesGrid.SelectAll();

    private void DetailsPanelChanged(object sender, RoutedEventArgs e)
    {
        var visible = sender is MenuItem mi && mi.IsChecked;
        DetailsCol.Width = visible ? new GridLength(300) : new GridLength(0);
    }
}
