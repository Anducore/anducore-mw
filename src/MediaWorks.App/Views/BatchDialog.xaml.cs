using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MediaWorks.App.Infrastructure;
using MediaWorks.Services.Editing;

using MediaWorks.App.Localization;

namespace MediaWorks.App.Views;

/// <summary>Composição de batch: sequência de passos + sets nomeados (settings).</summary>
public partial class BatchDialog
{
    private readonly ObservableCollection<BatchStep> _steps = [];
    private List<BatchSet> _sets = [];

    /// <summary>Passos escolhidos (preenchido ao clicar em Executar).</summary>
    public List<BatchStep>? Result { get; private set; }

    /// <summary>
    /// Dry-run: recebe os passos atuais e retorna (imagem prévia, notas dos
    /// passos simulados). Injetado pelo App — usa o 1º arquivo selecionado.
    /// </summary>
    public Func<List<BatchStep>, Task<(System.Windows.Media.Imaging.BitmapSource? Image, string Notes)>>?
        PreviewProvider { get; set; }

    public BatchDialog()
    {
        InitializeComponent();
        StepsBox.ItemsSource = _steps;
        LoadSets();
    }

    private void LoadSets()
    {
        var json = AppSettings.Get("batchSets");
        try
        {
            _sets = json is null ? []
                : JsonSerializer.Deserialize<List<BatchSet>>(json) ?? [];
        }
        catch { _sets = []; }
        SetBox.ItemsSource = _sets;
        if (_sets.Count > 0) SetBox.SelectedIndex = 0;
    }

    private void SaveSets()
        => AppSettings.Set("batchSets", _sets);

    private void OnSetChanged(object s, SelectionChangedEventArgs e)
    {
        if (SetBox.SelectedItem is not BatchSet set) return;
        _steps.Clear();
        foreach (var step in set.Steps) _steps.Add(step);
    }

    private void OnAddStep(object s, RoutedEventArgs e)
    {
        if (OpBox.SelectedItem is not ComboBoxItem item) return;
        var op = item.Tag as string ?? "rotate";
        var a = string.IsNullOrWhiteSpace(ArgA.Text) ? null : ArgA.Text.Trim();
        var b = string.IsNullOrWhiteSpace(ArgB.Text) ? null : ArgB.Text.Trim();
        _steps.Add(new BatchStep(op, a, b));
        ArgA.Clear(); ArgB.Clear();
    }

    private void OnRemoveStep(object s, RoutedEventArgs e)
    {
        if (StepsBox.SelectedIndex >= 0) _steps.RemoveAt(StepsBox.SelectedIndex);
    }

    private void OnMoveUp(object s, RoutedEventArgs e) => Move(-1);
    private void OnMoveDown(object s, RoutedEventArgs e) => Move(1);

    private void Move(int dir)
    {
        var i = StepsBox.SelectedIndex;
        var j = i + dir;
        if (i < 0 || j < 0 || j >= _steps.Count) return;
        (_steps[i], _steps[j]) = (_steps[j], _steps[i]);
        StepsBox.SelectedIndex = j;
    }

    private void OnSaveSet(object s, RoutedEventArgs e)
    {
        var name = InputDialog.Show(Strings.Get("M_Salvar_set"), Strings.Get("M_Nome_do_set"), Strings.Get("M_Meu_set"));
        if (string.IsNullOrWhiteSpace(name)) return;
        _sets.RemoveAll(x => x.Name == name);
        _sets.Add(new BatchSet { Name = name, Steps = [.. _steps] });
        SaveSets();
        LoadSets();
        SetBox.SelectedItem = _sets.FirstOrDefault(x => x.Name == name);
    }

    private void OnDeleteSet(object s, RoutedEventArgs e)
    {
        if (SetBox.SelectedItem is not BatchSet set) return;
        _sets.Remove(set);
        SaveSets();
        LoadSets();
    }

    private async void OnPreview(object s, RoutedEventArgs e)
    {
        if (PreviewProvider is null) return;
        PreviewBtn.IsEnabled = false;
        try
        {
            var (img, notes) = await PreviewProvider([.. _steps]);
            PreviewImg.Source = img;
            PreviewNotes.Text = notes;
        }
        catch (Exception ex) { PreviewNotes.Text = ex.Message; }
        finally { PreviewBtn.IsEnabled = true; }
    }

    private void OnRun(object s, RoutedEventArgs e)
    {
        if (_steps.Count == 0) { Close(); return; }
        Result = [.. _steps];
        DialogResult = true;
        Close();
    }
}
