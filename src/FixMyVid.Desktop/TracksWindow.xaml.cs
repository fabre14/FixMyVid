using System.Windows;

namespace FixMyVid.Next;

public partial class TracksWindow : Window
{
    public TrackSelection? Selection { get; private set; }
    public bool ChooseByLanguage { get; private set; }

    public TracksWindow(IEnumerable<TrackOption> video, IEnumerable<TrackOption> audio, IEnumerable<TrackOption> subtitles)
    {
        InitializeComponent();
        VideoList.ItemsSource = video.ToList();
        AudioList.ItemsSource = audio.ToList();
        SubtitleList.ItemsSource = subtitles.ToList();
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var video = VideoList.Items.Cast<TrackOption>().Where(track => track.IsSelected).Select(track => track.Position).ToList();
        if (video.Count == 0) { MessageBox.Show("Conserva al menos una pista de vídeo.", "Pistas", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        Selection = new TrackSelection(video, AudioList.Items.Cast<TrackOption>().Where(track => track.IsSelected).Select(track => track.Position).ToList(), SubtitleList.Items.Cast<TrackOption>().Where(track => track.IsSelected).Select(track => track.Position).ToList(), ConvertAudioCheck.IsChecked == true, ConvertVideoCheck.IsChecked == true);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    private void Languages_Click(object sender, RoutedEventArgs e) { ChooseByLanguage = true; DialogResult = false; }
}

public sealed class TrackOption
{
    public TrackOption(int position, string label) { Position = position; Label = label; }
    public int Position { get; }
    public string Label { get; }
    public bool IsSelected { get; set; } = true;
}
public sealed record TrackSelection(IReadOnlyList<int> VideoPositions, IReadOnlyList<int> AudioPositions, IReadOnlyList<int> SubtitlePositions, bool ConvertAudio, bool ConvertVideo);
