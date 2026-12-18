using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private CancellationTokenSource? _healthScan;

    private async void CheckHealth_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasInlineTool || sender is not MenuItem { Tag: string mode } || _selectedFolder is not { } folder) return;
        if (HasHiddenMarks && !mode.StartsWith("Library", StringComparison.Ordinal))
        {
            ActivityText.Text = "Show all marked videos or clear hidden marks before scanning the selection.";
            return;
        }
        var marked = _allResults.Where(item => item.SelectedForAction).ToArray();
        var targets = mode.StartsWith("Library", StringComparison.Ordinal) ? _allResults.ToArray() :
            marked.Length > 0 ? marked : FilesGrid.SelectedItem is AnalysisItem focused ? [focused] : [];
        if (targets.Length == 0) { ActivityText.Text = "Select a file or open a library."; return; }
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null) { ActivityText.Text = "The media tools could not be resolved."; return; }
        using var scan = new CancellationTokenSource();
        _healthScan = scan;
        SetAnalysisBusy(true);
        CancelConversionButton.Content = "Cancel scan";
        CancelConversionButton.IsEnabled = true;
        CancelConversionButton.Visibility = Visibility.Visible;
        var checkedCount = 0;
        try
        {
            var settings = await MediaBridge.RunAsync<SettingsBridgeResponse>(MediaBridge.CreateRequest(
                script, "-BridgeGetSettings", folder, CurrentProfile, IncludeSubfoldersCheck.IsChecked == true));
            if (!StudioWorkspace.HasFfmpeg(settings)) throw new InvalidOperationException("Set working FFmpeg and FFprobe paths in Settings.");
            var engine = new RestorationEngine(settings.FfmpegDetected, settings.FfprobeDetected);
            var deep = mode.EndsWith("Deep", StringComparison.Ordinal);
            AnalysisProgress.IsIndeterminate = false;
            AnalysisProgress.Value = 0;
            foreach (var item in targets)
            {
                scan.Token.ThrowIfCancellationRequested();
                ActivityText.Text = $"Checking {checkedCount + 1}/{targets.Length} · {item.RelativePath}";
                item.Health = await engine.CheckHealthAsync(item.FilePath, deep, scan.Token);
                AnalysisProgress.Value = ++checkedCount * 100d / targets.Length;
                FilesGrid.Items.Refresh();
                UpdateDetails();
            }
            ActivityText.Text = $"Integrity · {checkedCount} checked · {targets.Count(item => item.Health?.Severity == HealthSeverity.Warning)} warnings · {targets.Count(item => item.Health?.Severity == HealthSeverity.Error)} errors";
        }
        catch (OperationCanceledException) when (scan.IsCancellationRequested)
        { ActivityText.Text = $"Integrity scan cancelled · {checkedCount} completed"; }
        catch (Exception ex) { ActivityText.Text = $"Integrity scan stopped. {ex.Message}"; }
        finally
        {
            _healthScan = null;
            CancelConversionButton.Visibility = Visibility.Collapsed;
            CancelConversionButton.Content = "Cancel";
            AnalysisProgress.IsIndeterminate = true;
            SetAnalysisBusy(false);
            ApplyFilter();
        }
    }

    private void SelectHealthIssues_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        SetFilter("Health issues");
        foreach (var item in _allResults)
            item.SelectedForAction = _visibleRows.Contains(item) && item.Status != "ERROR" && item.Health is { Severity: > HealthSeverity.OK };
        FilesGrid.Items.Refresh();
        UpdateConversionAvailability();
        ActivityText.Text = $"{_allResults.Count(item => item.SelectedForAction)} affected files selected for processing";
    }

    private void ExportHealth_Click(object sender, RoutedEventArgs e)
    {
        var entries = _allResults.Where(item => item.Health is not null).Select(item => new { item.RelativePath, item.Health }).ToArray();
        if (entries.Length == 0) { ActivityText.Text = "Run an integrity scan before exporting."; return; }
        var picker = new SaveFileDialog { Filter = "JSON report (*.json)|*.json", FileName = "fixmyvid-integrity.json" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(picker.FileName, JsonSerializer.Serialize(new { ScannedAt = DateTimeOffset.UtcNow, Files = entries },
                new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } }));
            ActivityText.Text = $"Integrity report saved · {entries.Length} files";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ActivityText.Text = ex.Message; }
    }
}
