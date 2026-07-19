using Microsoft.Win32;
using System.Windows;

namespace FixMyVid.Next;

public partial class SettingsWindow : Window
{
    public SettingsWindow(SettingsInfo settings)
    {
        InitializeComponent();
        FfmpegPathText.Text = settings.FfmpegPath;
        FfprobePathText.Text = settings.FfprobePath;
        PostConversionValidationCheck.IsChecked = settings.PostConversionValidation;
        ApiStatusText.Text = settings.HasOpenSubtitlesApiKey ? "An OpenSubtitles key is saved for this Windows user." : "No OpenSubtitles key is saved.";
        RenameProviderStatusText.Text = $"TMDb: {(settings.HasTmdbApiKey ? "configured" : "no key")} · TheTVDB: {(settings.HasTheTvdbApiKey ? "configured" : "no key")} · TheTVDB PIN: {(settings.HasTheTvdbSubscriberPin ? "configured" : "not configured")} · OMDb: {(settings.HasOmdbApiKey ? "configured" : "no key")}.";
        DiagnosticsText.Text = $"FFmpeg: {settings.FfmpegDetected}\nFFprobe: {settings.FfprobeDetected}";
    }

    public SettingsUpdate? Update { get; private set; }
    private void BrowseFfmpeg_Click(object sender, RoutedEventArgs e) => Browse(FfmpegPathText, "Select ffmpeg.exe");
    private void BrowseFfprobe_Click(object sender, RoutedEventArgs e) => Browse(FfprobePathText, "Select ffprobe.exe");
    private static void Browse(System.Windows.Controls.TextBox box, string title) { var picker = new OpenFileDialog { Title = title, Filter = "Executable (*.exe)|*.exe" }; if (picker.ShowDialog() == true) box.Text = picker.FileName; }
    private void Save_Click(object sender, RoutedEventArgs e) { Update = new SettingsUpdate(FfmpegPathText.Text, FfprobePathText.Text, PostConversionValidationCheck.IsChecked == true, OpenSubtitlesKeyBox.Password, ClearApiKeyCheck.IsChecked == true, TmdbKeyBox.Password, TheTvdbKeyBox.Password, TheTvdbPinBox.Password, OmdbKeyBox.Password); DialogResult = true; }
    private void About_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed record SettingsInfo(string FfmpegPath, string FfprobePath, string FfmpegDetected, string FfprobeDetected, bool HasOpenSubtitlesApiKey, bool HasTmdbApiKey, bool HasTheTvdbApiKey, bool HasTheTvdbSubscriberPin, bool HasOmdbApiKey, bool PostConversionValidation);
public sealed record SettingsUpdate(string FfmpegPath, string FfprobePath, bool PostConversionValidation, string OpenSubtitlesApiKey, bool ClearOpenSubtitlesApiKey, string TmdbApiKey, string TheTvdbApiKey, string TheTvdbSubscriberPin, string OmdbApiKey);
