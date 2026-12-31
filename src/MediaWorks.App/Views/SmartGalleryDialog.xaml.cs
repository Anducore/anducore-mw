using System.Windows;
using System.Windows.Controls;
using MediaWorks.Core.Entities;

namespace MediaWorks.App.Views;

public partial class SmartGalleryDialog
{
    private static readonly string[] KindLabels =
        ["Todos", "Imagens", "RAW", "Vídeos", "Áudio", "Fontes", "Vetores", "3D", "Docs", "Zips"];
    private static readonly FileKind?[] KindValues =
    [
        null, FileKind.Image, FileKind.Raw, FileKind.Video, FileKind.Audio,
        FileKind.Font, FileKind.Vector, FileKind.Model3D, FileKind.Document, FileKind.Archive
    ];

    public SmartGalleryDialog()
    {
        InitializeComponent();
        foreach (var l in KindLabels) KindBox.Items.Add(new ComboBoxItem { Content = l });
        KindBox.SelectedIndex = 0;
    }

    public string GalleryName => NameBox.Text.Trim();

    public SmartGalleryRule BuildRule()
    {
        var ki = KindBox.SelectedIndex;
        return new SmartGalleryRule
        {
            Kind = ki >= 0 && ki < KindValues.Length ? KindValues[ki] : null,
            MinRating = RatingBox.SelectedIndex > 0 ? (byte)RatingBox.SelectedIndex : null,
            Keyword = string.IsNullOrWhiteSpace(KeywordBox.Text) ? null : KeywordBox.Text.Trim(),
            NameLike = string.IsNullOrWhiteSpace(NameLikeBox.Text) ? null : NameLikeBox.Text.Trim(),
        };
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (GalleryName.Length == 0)
        {
            MessageBox.Show("Informe um nome para a galeria.", "MediaWorks");
            return;
        }
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
