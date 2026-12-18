using System.Windows;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private HardwareProfile? _hardware;

    private async Task RefreshHardwareAsync()
    {
        _hardware = await HardwareProfile.ReadAsync();
        if (!IsLoaded) return;
        static string Format(long? memory) => memory is long mib ? $"{mib / 1024d:0.0} GiB free" : "unavailable";
        HardwareStatus.Text = $"RAM · {Format(_hardware.FreeRamMiB)}\nVRAM · {Format(_hardware.FreeVramMiB)}";
        ActiveRestoration?.ShowHardwareAdvice(_hardware);
    }

    private async Task CreateSceneChaptersAsync(AnalysisItem item, string folder)
    {
        if (_queue?.HasActive == true)
        {
            ActivityText.Text = "Wait for active queue jobs before scanning scenes.";
            return;
        }
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null) return;
        using var scan = new CancellationTokenSource();
        _healthScan = scan;
        SetAnalysisBusy(true);
        CancelConversionButton.Content = "Cancel scan";
        CancelConversionButton.IsEnabled = true;
        CancelConversionButton.Visibility = Visibility.Visible;
        ActivityText.Text = "Detecting scene changes…";
        try
        {
            RequireIdleQueue();
            var settings = await MediaBridge.RunAsync<SettingsBridgeResponse>(MediaBridge.CreateRequest(
                script, "-BridgeGetSettings", folder, CurrentProfile, IncludeSubfoldersCheck.IsChecked == true));
            if (!StudioWorkspace.HasFfmpeg(settings)) throw new InvalidOperationException("Set working FFmpeg and FFprobe paths in Settings.");
            var engine = new RestorationEngine(settings.FfmpegDetected, settings.FfprobeDetected);
            var (output, chapters) = await engine.WriteSceneChaptersAsync(item.FilePath, scan.Token);
            if (output is not null) ShowOutputs(output);
            ActivityText.Text = output is null ? "No scene changes found. No copy created." : $"Created {chapters} chapters · {output}";
        }
        catch (OperationCanceledException) when (scan.IsCancellationRequested) { ActivityText.Text = "Scene scan cancelled."; }
        catch (Exception ex) { ActivityText.Text = $"Could not create scene chapters. {ex.Message}"; }
        finally
        {
            _healthScan = null;
            CancelConversionButton.Visibility = Visibility.Collapsed;
            CancelConversionButton.Content = "Cancel";
            SetAnalysisBusy(false);
        }
    }
}
