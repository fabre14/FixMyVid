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
        SubtitleList.ItemsSource = subtitles.ToList();
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        Selection = TrackSelection.FromOptions(VideoList.Items.Cast<TrackOption>(), AudioList.Items.Cast<TrackOption>(),
            SubtitleList.Items.Cast<TrackOption>(), ConvertAudioCheck.IsChecked == true, ConvertVideoCheck.IsChecked == true);
        if (Selection is null)
        {
            Report("Conserva al menos una pista de vídeo.");
            return;
        }
        Complete(true);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Complete(false);
    private void Languages_Click(object sender, RoutedEventArgs e) { ChooseByLanguage = true; Complete(false); }
}
