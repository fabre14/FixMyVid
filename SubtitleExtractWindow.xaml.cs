using System.Windows;

namespace FixMyVid.Next;

public partial class SubtitleExtractWindow : Window
{
    public SubtitleExtractSelection? Selection { get; private set; }
    public SubtitleExtractWindow(IEnumerable<TrackOption> tracks) { InitializeComponent(); TracksList.ItemsSource = tracks.ToList(); }
    private void Extract_Click(object sender, RoutedEventArgs e)
    {
        var positions = TracksList.Items.Cast<TrackOption>().Where(track => track.IsSelected).Select(track => track.Position).ToList();
        if (positions.Count == 0) { MessageBox.Show("Select at least one subtitle track.", "Extract subtitles", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        Selection = new SubtitleExtractSelection(positions, ConvertToSrtCheck.IsChecked == true); DialogResult = true;
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed record SubtitleExtractSelection(IReadOnlyList<int> Positions, bool ConvertToSrt);
