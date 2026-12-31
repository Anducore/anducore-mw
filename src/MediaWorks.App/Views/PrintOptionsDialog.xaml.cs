using System.Windows;
using System.Windows.Controls;

namespace MediaWorks.App.Views;

/// <summary>Opções do contact sheet: N-up, legendas, moldura, header/footer.</summary>
public sealed record PrintOptions(
    int Columns = 2,
    string Caption = "name",   // none | name | name_dims | name_date
    bool Frame = false,
    bool Header = true,
    bool Footer = true);

public partial class PrintOptionsDialog
{
    public PrintOptions Options { get; private set; } = new();

    public PrintOptionsDialog()
    {
        InitializeComponent();
    }

    private void OnOk(object s, RoutedEventArgs e)
    {
        var cols = (ColsBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "2";
        var caption = (CaptionBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "name";
        Options = new PrintOptions(
            int.Parse(cols), caption,
            FrameBox.IsChecked == true,
            HeaderBox.IsChecked == true,
            FooterBox.IsChecked == true);
        DialogResult = true;
        Close();
    }
}
