using Microsoft.Win32;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class SettingsWindow : Window
{
    public SettingsWindow(SettingsInfo settings)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DialogSizing.Constrain(this);
        FfmpegPathText.Text = settings.FfmpegPath;
        FfprobePathText.Text = settings.FfprobePath;
        PostConversionValidationCheck.IsChecked = settings.PostConversionValidation;
        DefaultDispatch.SelectedIndex = settings.QueueByDefault ? 1 : 0;
        ParallelJobs.IsEnabled = settings.QueueLimit is not null;
        ParallelJobs.SelectedIndex = (settings.QueueLimit ?? 1) - 1;
        CachePath.Text = RestorationTools.Cache;
        VersionText.Text = $"Fix My Vid · {typeof(SettingsWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]}";
        DiagnosticsText.Text = $"FFmpeg · {DisplayPath(settings.FfmpegDetected)}{Environment.NewLine}FFprobe · {DisplayPath(settings.FfprobeDetected)}";
    }

    private static string DisplayPath(string detected) => string.IsNullOrWhiteSpace(detected) ? "Not found" : detected;

    public SettingsUpdate? Update { get; private set; }

    private void BrowseFfmpeg_Click(object sender, RoutedEventArgs e) => Browse(FfmpegPathText, "Select ffmpeg.exe");
    private void BrowseFfprobe_Click(object sender, RoutedEventArgs e) => Browse(FfprobePathText, "Select ffprobe.exe");

    private void Browse(TextBox box, string title)
    {
        var picker = new OpenFileDialog { Title = title, Filter = "Executable (*.exe)|*.exe" };
        if (picker.ShowDialog(this) == true) box.Text = picker.FileName;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Update = new(FfmpegPathText.Text, FfprobePathText.Text, PostConversionValidationCheck.IsChecked == true,
            DefaultDispatch.SelectedIndex == 1, ParallelJobs.IsEnabled ? ParallelJobs.SelectedIndex + 1 : null);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed record SettingsInfo(string FfmpegPath, string FfprobePath, string FfmpegDetected, string FfprobeDetected,
    bool PostConversionValidation, bool QueueByDefault, int? QueueLimit);
public sealed record SettingsUpdate(string FfmpegPath, string FfprobePath, bool PostConversionValidation, bool QueueByDefault, int? QueueLimit);
