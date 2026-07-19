using System.Windows;

namespace FixMyVid.Next;

public partial class SubtitlesWindow : Window
{
    public SubtitleAction? Action { get; private set; }

    public SubtitlesWindow() => InitializeComponent();

    private void EmbedSingle_Click(object sender, RoutedEventArgs e) => Choose(SubtitleAction.EmbedSingle);
    private void EmbedBatch_Click(object sender, RoutedEventArgs e) => Choose(SubtitleAction.EmbedBatch);
    private void Extract_Click(object sender, RoutedEventArgs e) => Choose(SubtitleAction.Extract);
    private void SearchOpenSubtitles_Click(object sender, RoutedEventArgs e)
    {
        SearchLanguage = (SearchLanguageCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "en";
        Choose(SubtitleAction.SearchOpenSubtitles);
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    private void Choose(SubtitleAction action) { Action = action; DialogResult = true; }
    public string SearchLanguage { get; private set; } = "en";
}

public enum SubtitleAction { EmbedSingle, EmbedBatch, Extract, SearchOpenSubtitles }
