using System.Windows;
using MediaWorks.Services.Editing;

namespace MediaWorks.App.Views;

public partial class BatchRenameDialog
{
    private readonly List<string> _names;

    public string Pattern => PatternBox.Text;
    public int StartAt => int.TryParse(StartBox.Text.Trim(), out var n) ? n : 1;

    public BatchRenameDialog(IEnumerable<string> fileNames)
    {
        _names = fileNames.ToList();
        InitializeComponent();
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        PreviewList.ItemsSource = BatchRenameService
            .Preview(_names, Pattern, StartAt)
            .Select(p => $"{p.Old}  →  {p.New}")
            .ToList();
    }

    private void OnInputChanged(object s, System.Windows.Controls.TextChangedEventArgs e)
        => RefreshPreview();

    private void OnCancel(object s, RoutedEventArgs e) { DialogResult = false; Close(); }

    private void OnOk(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Pattern)) return;
        DialogResult = true;
        Close();
    }
}
