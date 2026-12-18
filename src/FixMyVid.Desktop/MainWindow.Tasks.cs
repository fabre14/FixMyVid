using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private void SetAnalysisBusy(bool busy)
    {
        _busy = busy;
        _queue?.ForegroundBusy(busy);
        if (!busy) WorkspaceEtaText.Text = "ETA · —";
        WorkspaceNavigation.IsEnabled = !busy && !HasInlineTool;
        ChooseFolderButton.IsEnabled = !busy && !HasInlineTool;
        SettingsButton.IsEnabled = !busy;
        BrandCombo.IsEnabled = !busy;
        ProfileCombo.IsEnabled = !busy;
        IncludeSubfoldersCheck.IsEnabled = !busy && _droppedFiles is null;
        SelectionTools.IsEnabled = !busy;
        FilesGrid.IsEnabled = SearchText.IsEnabled = FilterCombo.IsEnabled = FileFilters.IsEnabled = !busy;
        AnalyzeButton.IsEnabled = !busy;
        UpdateConversionAvailability();
        AnalysisProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CancelConversion_Click(object sender, RoutedEventArgs e)
    {
        if (_healthScan is { } health)
        {
            health.Cancel();
            CancelConversionButton.IsEnabled = false;
            return;
        }
        if (ActiveRestoration is { IsWorking: true } restoration)
        {
            restoration.Cancel();
            CancelConversionButton.IsEnabled = false;
            return;
        }
        if (string.IsNullOrWhiteSpace(_conversionCancelSignalPath)) return;
        try { File.WriteAllText(_conversionCancelSignalPath, "cancel"); }
        catch (Exception ex) { ActivityText.Text = $"Cancellation could not be requested: {ex.Message}"; return; }
        CancelConversionButton.IsEnabled = false;
        ActivityText.Text = "Cancellation requested. Completed outputs are kept.";
    }

    private string[] _publishedOutputs = [];

    private void ClearOutput()
    {
        _publishedOutputs = [];
        OpenOutputFolderButton.Visibility = Visibility.Collapsed;
        OpenOutputFolderButton.ContextMenu = null;
    }

    private void ShowOutputs(params string[] paths)
    {
        ClearOutput();
        _publishedOutputs = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (_publishedOutputs.Length == 0) return;
        OpenOutputFolderButton.Content = _publishedOutputs.Length == 1 ? "Show output" : $"Outputs ({_publishedOutputs.Length}) ▾";
        OpenOutputFolderButton.ToolTip = _publishedOutputs[0];
        OpenOutputFolderButton.Visibility = Visibility.Visible;
    }

    private void OpenOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_publishedOutputs is [var path]) { RevealOutput(path); return; }
        if (_publishedOutputs.Length == 0) return;
        var menu = new ContextMenu();
        foreach (var file in _publishedOutputs)
        {
            var entry = new MenuItem { Header = new TextBlock { Text = file } };
            entry.Click += (_, _) => RevealOutput(file);
            menu.Items.Add(entry);
        }
        OpenOutputFolderButton.ContextMenu = menu;
        OpenMenu_Click(sender, e);
    }

    private void RevealOutput(string file)
    {
        if (!File.Exists(file)) { ActivityText.Text = "The output is no longer available."; return; }
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
            {
                UseShellExecute = false,
                Arguments = $"/select,\"{file}\""
            });
        }
        catch (Exception ex) { ActivityText.Text = $"The output folder could not be opened: {ex.Message}"; }
    }

    private void ConversionProgressTimer_Tick(object? sender, EventArgs e)
    {
        if (_conversionProgressPath is not string path || !CancelConversionButton.IsEnabled) return;
        ConversionProgress? progress;
        try
        {
            using var snapshot = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            progress = JsonSerializer.Deserialize<ConversionProgress>(snapshot);
        }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }
        catch (JsonException) { return; }

        if (progress is null || progress.Total <= 0 || progress.Index < 1 || progress.Index > progress.Total) return;
        var filePercent = Math.Clamp(progress.FilePercent, 0, 100);
        var completedUnits = progress.Index - 1 + filePercent / 100d;
        AnalysisProgress.IsIndeterminate = false;
        AnalysisProgress.Value = completedUnits / progress.Total * 100d;
        var remaining = completedUnits > 0
            ? TimeSpan.FromSeconds((DateTimeOffset.Now - _conversionStartedAt).TotalSeconds / completedUnits * (progress.Total - completedUnits))
            : TimeSpan.Zero;
        WorkspaceEtaText.Text = completedUnits > 0 ? $"ETA · {FormatEta(remaining)}" : "ETA · —";
        ActivityText.Text = $"Working on {progress.Index} of {progress.Total}: {Path.GetFileName(progress.Path)} ({filePercent}%)";
    }

    private static string FormatEta(TimeSpan eta) => eta.TotalHours >= 1 ? $"{(int)eta.TotalHours}h {eta.Minutes}m" : eta.TotalMinutes >= 1 ? $"{(int)eta.TotalMinutes}m {eta.Seconds}s" : $"{Math.Max(0, (int)eta.TotalSeconds)}s";

    private static async Task<TrackInspectionResponse> RunTrackInspectionAsync(string script, string folder, string profileId, bool includeSubfolders, string filePath)
    {
        var startInfo = MediaBridge.CreateRequest(script, "-BridgeInspectTracks", folder, profileId, includeSubfolders);
        startInfo.ArgumentList.Add("-BridgeFilePath"); startInfo.ArgumentList.Add(filePath);
        return await MediaBridge.RunAsync<TrackInspectionResponse>(startInfo);
    }

    private async Task<ConversionResponse> RunTrackApplyAsync(string script, string folder, string profileId, bool includeSubfolders, IEnumerable<string> filePaths, TrackSelection selection)
    {
        var startInfo = ConversionWorkspace.PrepareTrackSelection(script, folder, profileId, includeSubfolders, filePaths, selection);
        return await RunBridgeWithTaskProgressAsync<ConversionResponse>(startInfo);
    }

    private void RequireIdleQueue()
    {
        if (_queue?.HasActive == true)
            throw new InvalidOperationException("Wait for active queue jobs to finish before running this task.");
    }

    private async Task<T> RunBridgeWithTaskProgressAsync<T>(ProcessStartInfo startInfo) where T : class
    {
        // Dispatch is suspended by SetAnalysisBusy. Check again here so a job admitted
        // during preview or track selection cannot overlap a foreground write.
        if (typeof(T) != typeof(AnalysisResponse)) RequireIdleQueue();
        _conversionCancelSignalPath = Path.Combine(Path.GetTempPath(), $"FixMyVid_cancel_{Guid.NewGuid():N}.signal");
        _conversionProgressPath = Path.Combine(Path.GetTempPath(), $"FixMyVid_progress_{Guid.NewGuid():N}.json");
        _conversionStartedAt = DateTimeOffset.Now;
        startInfo.ArgumentList.Add("-BridgeCancelSignalPath"); startInfo.ArgumentList.Add(_conversionCancelSignalPath);
        startInfo.ArgumentList.Add("-BridgeProgressPath"); startInfo.ArgumentList.Add(_conversionProgressPath);
        CancelConversionButton.Content = "Cancel task";
        CancelConversionButton.Visibility = Visibility.Visible;
        CancelConversionButton.IsEnabled = true;
        AnalysisProgress.IsIndeterminate = true;
        AnalysisProgress.Value = 0;
        _conversionProgressTimer.Start();
        try
        {
            return await MediaBridge.RunAsync<T>(startInfo);
        }
        finally
        {
            _conversionProgressTimer.Stop();
            MediaBridge.TryDelete(_conversionCancelSignalPath);
            MediaBridge.TryDelete(_conversionProgressPath);
            _conversionCancelSignalPath = null;
            _conversionProgressPath = null;
            AnalysisProgress.IsIndeterminate = true;
            CancelConversionButton.Content = "Cancel";
            CancelConversionButton.Visibility = Visibility.Collapsed;
        }
    }

}
