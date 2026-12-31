using System.Windows;
using System.Windows.Controls;
using MediaWorks.Core.Entities;

using MediaWorks.App.Localization;

namespace MediaWorks.App.Views;

public partial class SearchDialog
{
    private static readonly string[] KindLabels =
        [Strings.Get("K_Todos"), Strings.Get("K_Imagens"), "RAW", Strings.Get("K_Videos"), Strings.Get("M_Audio"), Strings.Get("K_Fontes"), Strings.Get("M_Vetores"), "3D", "Docs", "Zips", Strings.Get("M_Outros")];
    private static readonly FileKind?[] KindValues =
    [
        null, FileKind.Image, FileKind.Raw, FileKind.Video, FileKind.Audio,
        FileKind.Font, FileKind.Vector, FileKind.Model3D, FileKind.Document,
        FileKind.Archive, FileKind.Other
    ];

    /// <summary>Nome escolhido ao clicar em "Salvar como busca…" (null = não salvou).</summary>
    public string? SavedName { get; private set; }

    public SearchDialog(IEnumerable<string> fieldNames)
    {
        InitializeComponent();
        foreach (var l in KindLabels) KindBox.Items.Add(new ComboBoxItem { Content = l });
        KindBox.SelectedIndex = 0;
        FieldBox.Items.Add(new ComboBoxItem { Content = Strings.Get("M_Nenhum") });
        foreach (var f in fieldNames) FieldBox.Items.Add(new ComboBoxItem { Content = f });
        FieldBox.SelectedIndex = 0;
    }

    private static string? OrNull(TextBox b)
        => string.IsNullOrWhiteSpace(b.Text) ? null : b.Text.Trim();

    private static string? TagOf(ComboBox box)
        => box.SelectedIndex > 0 ? (box.SelectedItem as ComboBoxItem)?.Tag as string : null;

    private static string? ComboText(ComboBox box)
        => box.SelectedIndex > 0 ? (box.SelectedItem as ComboBoxItem)?.Content as string : null;

    public SearchCriteria BuildCriteria() => new()
    {
        Term = OrNull(TermBox),
        NameLike = OrNull(NameBox),
        Kind = KindBox.SelectedIndex >= 0 && KindBox.SelectedIndex < KindValues.Length
            ? KindValues[KindBox.SelectedIndex] : null,
        MinRating = RatingBox.SelectedIndex > 0 ? (byte)RatingBox.SelectedIndex : null,
        ColorLabel = TagOf(LabelBox),
        Flag = TagOf(FlagBox) is { } t ? sbyte.Parse(t) : null,
        Keyword = OrNull(KeywordBox),
        FieldName = ComboText(FieldBox),
        FieldValue = OrNull(FieldValueBox),
        ModifiedFrom = FromPicker.SelectedDate?.ToUniversalTime(),
        ModifiedTo = ToPicker.SelectedDate?.AddDays(1).AddTicks(-1).ToUniversalTime(),
    };

    private void OnSearchClick(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var name = InputDialog.Show(Strings.Get("M_Salvar_busca"), Strings.Get("M_Nome_busca"), owner: this);
        if (string.IsNullOrWhiteSpace(name)) return;
        SavedName = name;
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
