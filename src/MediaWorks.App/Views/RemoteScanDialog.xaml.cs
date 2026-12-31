using System.Windows;
using System.Windows.Controls;

using MediaWorks.App.Localization;

namespace MediaWorks.App.Views;

public partial class RemoteScanDialog
{
    public RemoteScanDialog()
    {
        InitializeComponent();
        OnProtoChanged(null, null);
    }

    public string Proto => (ProtoBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "ftp";
    public string Host => HostBox.Text.Trim();
    public int Port => int.TryParse(PortBox.Text, out var p) ? p : DefaultPort;
    public string User => UserBox.Text.Trim();
    public string Password => PassBox.Password;
    public string BasePath => string.IsNullOrWhiteSpace(PathBox.Text) ? "/" : PathBox.Text.Trim();
    public string? Label => string.IsNullOrWhiteSpace(LabelBox.Text) ? null : LabelBox.Text.Trim();
    public bool UseSsl => Proto == "ftps";
    public int DefaultPort => Proto == "sftp" ? 22 : 21;

    private void OnProtoChanged(object? sender, SelectionChangedEventArgs? e)
    {
        if (PortBox is not null &&
            (!int.TryParse(PortBox.Text, out var p) || p is 21 or 22))
            PortBox.Text = DefaultPort.ToString();
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (Host.Length == 0)
        {
            MessageBox.Show(Strings.Get("M_Informe_host"), "MediaWorks");
            return;
        }
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
