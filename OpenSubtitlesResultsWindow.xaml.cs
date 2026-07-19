using System.Windows;

namespace FixMyVid.Next;

public partial class OpenSubtitlesResultsWindow : Window
{
    public OpenSubtitleResult? SelectedResult { get; private set; }
    public OpenSubtitlesResultsWindow(IEnumerable<OpenSubtitleResult> results) { InitializeComponent(); ResultsGrid.ItemsSource = results.ToList(); if (ResultsGrid.Items.Count > 0) ResultsGrid.SelectedIndex = 0; }
    private void Download_Click(object sender, RoutedEventArgs e) { if (ResultsGrid.SelectedItem is not OpenSubtitleResult result) { MessageBox.Show("Select a result.", "OpenSubtitles", MessageBoxButton.OK, MessageBoxImage.Warning); return; } SelectedResult = result; DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed class OpenSubtitleResult
{
    public int FileId { get; set; }
    public string Language { get; set; } = "";
    public string Release { get; set; } = "";
    public bool HashMatch { get; set; }
    public string HashLabel => HashMatch ? "Yes" : "No";
    public string Rating { get; set; } = "";
    public string Downloads { get; set; } = "";
    public bool Forced { get; set; }
    public bool HearingImpaired { get; set; }
    public string FlagsLabel => Forced ? "Forced" : HearingImpaired ? "SDH" : "Standard";
    public string MatchMode { get; set; } = "";
}
