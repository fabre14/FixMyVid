using System.Windows;

namespace FixMyVid.Next;

public partial class TracksPanel : StudioToolPanel
{
    public TrackSelection? Selection { get; private set; }
    public bool ChooseByLanguage { get; private set; }

    public TracksPanel(IEnumerable<TrackOption> video, IEnumerable<TrackOption> audio, IEnumerable<TrackOption> subtitles)
    {
        InitializeComponent();
        VideoList.ItemsSource = video.ToList();
        AudioList.ItemsSource = audio.ToList();
        var tracks = subtitles.ToList();
        SubtitleList.ItemsSource = tracks;
        SubtitleLanguage.ItemsSource = tracks.Select(t => t.Language).Distinct().Order().ToArray();
        SubtitleLanguage.SelectedIndex = 0;
        KeepLanguage.IsEnabled = ConvertSrt.IsEnabled = tracks.Count > 0;
    }

    private void KeepLanguage_Click(object sender, RoutedEventArgs e)
    {
        if (SubtitleLanguage.SelectedItem is not string language) return;
        foreach (TrackOption option in SubtitleList.Items) option.IsSelected = option.Language == language;
        SubtitleList.Items.Refresh();
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e) => Mark(sender, true);
    private void DeselectAll_Click(object sender, RoutedEventArgs e) => Mark(sender, false);

    private void Mark(object sender, bool selected)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string name } ||
            FindName(name) is not System.Windows.Controls.ListBox list) return;
        foreach (TrackOption track in list.Items) track.IsSelected = selected;
        list.Items.Refresh();
    }

    internal void Restore(TrackSelection? selection)
    {
        if (selection is null) return;
        void Set(System.Windows.Controls.ItemsControl list, IReadOnlyList<int> positions)
        {
            foreach (TrackOption track in list.Items) track.IsSelected = positions.Contains(track.Position);
            list.Items.Refresh();
        }
        Set(VideoList, selection.VideoPositions);
        Set(AudioList, selection.AudioPositions);
        Set(SubtitleList, selection.SubtitlePositions);
        ConvertSrt.IsChecked = selection.ToSrt;
        ConvertAudioCheck.IsChecked = selection.ConvertAudio;
        ConvertVideoCheck.IsChecked = selection.ConvertVideo;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        Selection = TrackSelection.FromOptions(VideoList.Items.Cast<TrackOption>(), AudioList.Items.Cast<TrackOption>(),
            SubtitleList.Items.Cast<TrackOption>(), ConvertAudioCheck.IsChecked == true, ConvertVideoCheck.IsChecked == true);
        if (Selection is null)
        {
            Report("Keep at least one video track.");
            return;
        }
        if (ConvertSrt.IsChecked == true)
        {
            if (Selection.SubtitlePositions.Count == 0 || SubtitleList.Items.Cast<TrackOption>()
                .Any(t => t.IsSelected && t.Codec is not ("ass" or "ssa" or "subrip" or "mov_text" or "webvtt" or "text")))
            {
                Report("Select text subtitles only for SRT. DVD and PGS tracks are images.");
                return;
            }
            Selection = Selection with { ToSrt = true };
        }
        Complete(true);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Complete(false);
    private void Languages_Click(object sender, RoutedEventArgs e) { ChooseByLanguage = true; Complete(false); }
}
