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

    private CancellationTokenSource? _automaticScan;

    private async void ScheduleQuickScan()
    {
        _automaticScan?.Cancel();
        if (_busy || _selectedFolder is not { } folder ||
            FilesGrid.SelectedItem is not AnalysisItem { Health: null, Status: not "ERROR" } item ||
            LocateLegacyFile("analizar_pelis_mejorado.ps1") is not { } script) return;
        using var scan = new CancellationTokenSource();
        _automaticScan = scan;
        HealthDetails.Text = "Checking a sample…";
        try
        {
            await Task.Delay(500, scan.Token);
            var engine = await MediaBridge.OpenEngineAsync(script, folder, CurrentProfile, IncludeSubfoldersCheck.IsChecked == true);
            scan.Token.ThrowIfCancellationRequested();
            var health = await engine.CheckHealthAsync(item.FilePath, false, scan.Token);
            if (!scan.IsCancellationRequested && item == FilesGrid.SelectedItem)
            {
                item.Health = health;
                UpdateDetails();
            }
        }
        catch (OperationCanceledException) when (scan.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!scan.IsCancellationRequested) HealthDetails.Text = $"Scan unavailable · {ex.Message}";
        }
        finally { if (_automaticScan == scan) _automaticScan = null; }
    }

    private async void CheckHealth_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasInlineTool || sender is not MenuItem { Tag: string mode } || _selectedFolder is not { } folder) return;
        var selection = CurrentSelection;
        if (selection.Hidden > 0 && !mode.StartsWith("Library", StringComparison.Ordinal))
        {
            ActivityText.Text = "Show all marked videos or clear hidden marks before scanning the selection.";
            return;
        }
        var marked = selection.Marked;
        var targets = mode.StartsWith("Library", StringComparison.Ordinal) ? Library.Items.ToArray() :
            marked.Count > 0 ? marked.ToArray() : selection.Focus is AnalysisItem focused ? [focused] : [];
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
            var engine = await MediaBridge.OpenEngineAsync(script, folder, CurrentProfile, IncludeSubfoldersCheck.IsChecked == true);
            var deep = mode.EndsWith("Deep", StringComparison.Ordinal);
            AnalysisProgress.IsIndeterminate = false;
            AnalysisProgress.Value = 0;
            foreach (var item in targets)
            {
                scan.Token.ThrowIfCancellationRequested();
                ActivityText.Text = $"Checking {checkedCount + 1}/{targets.Length} · {item.RelativePath}";
                item.Health = await engine.CheckHealthAsync(item.FilePath, deep, scan.Token);
                AnalysisProgress.Value = ++checkedCount * 100d / targets.Length;
                if (item == FilesGrid.SelectedItem) UpdateDetails();
            }
            DetailsContent.IsExpanded = true;
            DetailsContent.BringIntoView();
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
        Library.ClearMarks();
        SetFilter(LibraryFilter.Issues);
        var count = Library.MarkVisible(item => item.Health is { Severity: > HealthSeverity.OK });
        UpdateQuickActions();
        ActivityText.Text = $"{count} affected files selected for processing";
    }

    private void ExportHealth_Click(object sender, RoutedEventArgs e)
    {
        var entries = Library.Items.Where(item => item.Health is not null).Select(item => new { item.RelativePath, item.Health }).ToArray();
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
