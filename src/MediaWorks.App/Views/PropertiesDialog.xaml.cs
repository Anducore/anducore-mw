using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using MediaWorks.App.ViewModels;
using MediaWorks.Services;

using MediaWorks.App.Localization;

namespace MediaWorks.App.Views;

public partial class PropertiesDialog
{
    public PropertiesDialog(FileCard card)
    {
        InitializeComponent();
        var f = card.Item;
        FileName.Text = f.Name;
        FilePath.Text = FileOpsService.AbsolutePath(f);
        var facts = new List<string?>
        {
            $"{f.Extension.ToUpperInvariant()} · {f.Size / 1024.0:0} KB",
            card.Dimensions.Length > 0 ? card.Dimensions : null,
            string.Format(Strings.Get("M_Modificado_em"), f.ModifiedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm")),
            card.Rating.Length > 0 ? card.Rating : null,
            card.ColorLabel is not null ? string.Format(Strings.Get("M_Label_fmt"), card.ColorLabel) : null,
            string.Format(Strings.Get("M_Volume_fmt"), card.VolumeName),
        }.Where(x => x is not null);
        FileFacts.Text = string.Join("   ·   ", facts);

        if (card.ThumbnailData is { Length: > 0 } data)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(data);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            PreviewImg.Source = bmp;
        }

        MetaList.ItemsSource = card.Metadata
            .OrderBy(kv => kv.Key)
            .Select(kv => new { kv.Key, kv.Value })
            .ToList();
    }
}
