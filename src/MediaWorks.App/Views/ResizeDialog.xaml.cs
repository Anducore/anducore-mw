using System.Windows;

namespace MediaWorks.App.Views;

public partial class ResizeDialog
{
    public int? TargetWidth => int.TryParse(WBox.Text.Trim(), out var w) && w > 0 ? w : null;
    public int? TargetHeight => int.TryParse(HBox.Text.Trim(), out var h) && h > 0 ? h : null;

    public ResizeDialog() => InitializeComponent();

    private void OnCancel(object s, RoutedEventArgs e) { DialogResult = false; Close(); }

    private void OnOk(object s, RoutedEventArgs e)
    {
        if (TargetWidth is null && TargetHeight is null) return;
        DialogResult = true;
        Close();
    }
}
