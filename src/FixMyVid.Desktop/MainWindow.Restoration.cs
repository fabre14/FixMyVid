using System.IO;
using System.Windows;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private async void Restoration_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || GetActionSelection() is not [var item]) return;
        await OpenRestorationAsync(item);
    }

    private async Task OpenRestorationAsync(AnalysisItem item, bool cropOnly = false, bool loudnessOnly = false)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || _selectedFolder is null) return;
        try
        {
            SetAnalysisBusy(true);
            ActivityText.Text = "Reading video and audio tracks…";
            var request = MediaBridge.CreateRequest(script, "-BridgeGetSettings", _selectedFolder,
                ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled", IncludeSubfoldersCheck.IsChecked == true);
            var settings = await MediaBridge.RunAsync<SettingsBridgeResponse>(request);
            if (!File.Exists(settings.FfmpegDetected) || !File.Exists(settings.FfprobeDetected))
                throw new InvalidOperationException("Set working FFmpeg and FFprobe paths in Settings.");
            var engine = new RestorationEngine(settings.FfmpegDetected, settings.FfprobeDetected);
            var media = await engine.InspectAsync(item.FilePath, CancellationToken.None);
            if (!loudnessOnly && media.Width > 0)
            {
                ActivityText.Text = "Checking the picture for interlacing…";
                using var timeLimit = new CancellationTokenSource(TimeSpan.FromSeconds(9));
                try { media = media with { Diagnosis = await engine.DiagnoseFieldsAsync(item.FilePath, media, timeLimit.Token) }; }
                catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException)
                {
                    // Field order can still be selected in the restoration dialog.
                }
            }
            SetAnalysisBusy(false);
            ActivityText.Text = "Ready";
            new RestorationWindow(item.FilePath, engine, media with
            {
                Hdr = media.Hdr || item.Hdr10 || item.DolbyVision,
                DolbyVision = media.DolbyVision || item.DolbyVision
            }, cropOnly, loudnessOnly) { Owner = this }.ShowDialog();
        }
        catch (Exception ex) { ActivityText.Text = $"Restoration could not open: {ex.Message}"; }
        finally { SetAnalysisBusy(false); }
    }
}
