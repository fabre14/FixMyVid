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
        Selection = TrackSelection.FromOptions(VideoList.Items.Cast<TrackOption>(), AudioList.Items.Cast<TrackOption>(),
            SubtitleList.Items.Cast<TrackOption>(), ConvertAudioCheck.IsChecked == true, ConvertVideoCheck.IsChecked == true);
        if (Selection is null)
        {
            MessageBox.Show("Conserva al menos una pista de vídeo.", "Pistas", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    private void Languages_Click(object sender, RoutedEventArgs e) { ChooseByLanguage = true; DialogResult = false; }
}
