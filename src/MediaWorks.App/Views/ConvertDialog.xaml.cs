using System.Windows;
using System.Windows.Controls;

namespace MediaWorks.App.Views;

public partial class ConvertDialog
{
    public string TargetExt => ((ComboBoxItem)FormatBox.SelectedItem).Tag.ToString()!;
    public int QualityValue => (int)Quality.Value;

    public ConvertDialog() => InitializeComponent();

    private void OnQualityChanged(object s, RoutedPropertyChangedEventArgs<double> e)
    {
        if (QText is not null) QText.Text = ((int)e.NewValue).ToString();
    }

    private void OnCancel(object s, RoutedEventArgs e) { DialogResult = false; Close(); }
    private void OnOk(object s, RoutedEventArgs e) { DialogResult = true; Close(); }
}
