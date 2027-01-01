using Microsoft.Win32;
using System.Reflection;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class SettingsWindow : Window
{
    private void History_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner=this }.ShowDialog();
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
        ExportFolder.Text = settings.ExportFolder ?? "";
        WebMargin.Text = settings.WebMarginPercent.ToString(System.Globalization.CultureInfo.InvariantCulture);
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

    private void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Select the Split and Web export output folder" };
        if (picker.ShowDialog(this) == true) ExportFolder.Text = picker.FolderName;
    }

    private async void CleanWork_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.IsEnabled = false;
        CleanupStatus.Text = "Checking temporary work…";
        try
        {
            var removed = await Task.Run(() => RestorationScratch.CleanOld(RestorationScratch.Root, DateTime.UtcNow));
            CleanupStatus.Text = removed == 0 ? "No abandoned work removed." : $"Removed {removed} abandoned work folders.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CleanupStatus.Text = "Temporary work could not be accessed.";
        }
        finally { button.IsEnabled = true; }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(WebMargin.Text, out var margin) || !WebExportOptions.ValidMargin(margin))
        {
            SettingsError.Text = "Enter a whole Web export margin between 4 and 20.";
            return;
        }
        var folder = ExportFolder.Text.Trim();
        if (folder.Length > 0 && (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)))
        {
            SettingsError.Text = "Choose an existing output folder, or clear the field to save beside the source.";
            return;
        }
        Update = new(FfmpegPathText.Text, FfprobePathText.Text, PostConversionValidationCheck.IsChecked == true,
            DefaultDispatch.SelectedIndex == 1, ParallelJobs.IsEnabled ? ParallelJobs.SelectedIndex + 1 : null, margin, folder.Length == 0 ? null : Path.GetFullPath(folder));
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed record SettingsInfo(string FfmpegPath, string FfprobePath, string FfmpegDetected, string FfprobeDetected,
    bool PostConversionValidation, bool QueueByDefault, int? QueueLimit, int WebMarginPercent = 6, string? ExportFolder = null);
public sealed record SettingsUpdate(string FfmpegPath, string FfprobePath, bool PostConversionValidation, bool QueueByDefault, int? QueueLimit, int WebMarginPercent = 6, string? ExportFolder = null);
