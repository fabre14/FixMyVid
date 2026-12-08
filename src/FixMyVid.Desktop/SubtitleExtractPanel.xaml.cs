using System.Windows;

namespace FixMyVid.Next;

public partial class SubtitleExtractPanel : StudioToolPanel
{
    public SubtitleExtractSelection? Selection { get; private set; }
    public SubtitleExtractPanel(IEnumerable<TrackOption> tracks) { InitializeComponent(); TracksList.ItemsSource = tracks.ToList(); }
    private void Extract_Click(object sender, RoutedEventArgs e)
    {
        var positions = TracksList.Items.Cast<TrackOption>().Where(track => track.IsSelected).Select(track => track.Position).ToList();
        if (positions.Count == 0) { Report("Select at least one subtitle track."); return; }
        Selection = new SubtitleExtractSelection(positions, ConvertToSrtCheck.IsChecked == true); Complete(true);
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Complete(false);
}

public sealed record SubtitleExtractSelection(IReadOnlyList<int> Positions, bool ConvertToSrt);
