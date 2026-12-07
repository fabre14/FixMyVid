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
    private async void Convert_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var selected = GetConversionTargets(GetActionSelection(), "RECOMMENDED");
        if (selected.Count > 0) await ConvertSelectedAsync(selected, "RECOMMENDED");
    }

    private async Task ConvertSelectedAsync(List<AnalysisItem> selected, string? manualConversionType, string dolbyQuality = "18")
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true);
            ActivityText.Text = $"Preparing conversion for {selected.Count} video(s)…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var request = MediaBridge.CreateRequest(script, "-BridgeConvert", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            if (!string.IsNullOrWhiteSpace(manualConversionType)) { request.ArgumentList.Add("-BridgeConversionType"); request.ArgumentList.Add(manualConversionType); }
            if (manualConversionType is "DOVI_HDR10" or "DOVI_SDR" or "RECOMMENDED") { request.ArgumentList.Add("-BridgeDolbyQuality"); request.ArgumentList.Add(dolbyQuality); }
            request.ArgumentList.Add("-BridgeFilePath"); foreach (var item in selected) request.ArgumentList.Add(item.FilePath);
            var result = await RunBridgeWithTaskProgressAsync<ConversionResponse>(request);
            ActivityText.Text = $"Conversion completed: {result.Converted} _fixed file(s) created. Originals are unchanged.";
            OpenOutputFolderButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ActivityText.Text = ex.Message.Contains("cancelled by user", StringComparison.OrdinalIgnoreCase)
                ? "Conversion cancelled. Completed _fixed files were kept and the active partial output was removed."
                : $"Conversion could not be completed: {ex.Message}";
        }
        finally
        {
            SetAnalysisBusy(false);
            UpdateConversionAvailability();
        }
    }

    private async void Tracks_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var selected = GetActionSelection();
        if (selected.Count == 0)
        {
            ActivityText.Text = "Select one or more analyzed files to edit their media tracks.";
            return;
        }
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true);
            ActivityText.Text = "Reading media tracks from the reference file…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var inspect = await RunTrackInspectionAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true, selected[0].FilePath);
            var tracks = inspect.Items ?? [];
            var dialog = new TracksWindow(tracks.Where(track => track.Type == "video").Select(track => new TrackOption(track.Position, track.Label)), tracks.Where(track => track.Type == "audio").Select(track => new TrackOption(track.Position, track.Label)), tracks.Where(track => track.Type == "subtitle").Select(track => new TrackOption(track.Position, track.Label))) { Owner = this };
            SetAnalysisBusy(false);
            var accepted = dialog.ShowDialog();
            if (dialog.ChooseByLanguage) { await ApplyLanguageProfileAsync(selected); return; }
            if (accepted != true || dialog.Selection is null) return;
            var confirmation = MessageBox.Show($"{selected.Count} _fixed file(s) will be created with the chosen tracks. Originals are never changed. Continue?", "Confirm track selection", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes) return;
            SetAnalysisBusy(true);
            ActivityText.Text = $"Applying the chosen tracks to {selected.Count} file(s)…";
            var result = await RunTrackApplyAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true, selected.Select(item => item.FilePath), dialog.Selection);
            ActivityText.Text = $"Acción por lote completada: {result.Converted} archivo(s) _fixed creados.";
        }
        catch (Exception ex)
        {
            ActivityText.Text = $"The chosen tracks could not be applied: {ex.Message}";
        }
        finally
        {
            SetAnalysisBusy(false);
            UpdateConversionAvailability();
        }
    }

    private async Task ApplyLanguageProfileAsync(List<AnalysisItem> selected)
    {
        if (_busy) return;
        if (selected.Count == 0) { ActivityText.Text = "Select one or more analyzed files before applying a batch media profile."; return; }
        var dialog = new BatchProfileWindow { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Selection is null) return;
        var languages = new List<string>(); if (dialog.Selection.Spanish) languages.Add("spa"); if (dialog.Selection.English) languages.Add("eng");
        var subtitleLanguages = new List<string>(); if (dialog.Selection.SubtitleSpanish) subtitleLanguages.Add("spa"); if (dialog.Selection.SubtitleEnglish) subtitleLanguages.Add("eng");
        var subtitleSummary = dialog.Selection.RemoveSubtitles ? "remove all subtitles" : dialog.Selection.KeepAllSubtitles ? "keep all subtitles" : $"keep only selected subtitle languages{(dialog.Selection.OtherSubtitles ? " plus other languages" : "")}";
        var summary = $"The profile will inspect each file independently, keep {(dialog.Selection.BestAudio ? "the best" : "all")} matching audio track(s), {subtitleSummary}{(dialog.Selection.ConvertAudio ? ", and convert retained audio to AC3 640k 5.1" : "")}. Originals remain unchanged.";
        if (MessageBox.Show(summary + "\n\nContinue?", "Confirm batch media profile", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = $"Applying language-aware profile to {selected.Count} file(s)…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var startInfo = MediaBridge.CreateRequest(script, "-BridgeApplyLanguageProfile", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            if (languages.Count > 0) { startInfo.ArgumentList.Add("-BridgeAudioLanguage"); foreach (var language in languages) startInfo.ArgumentList.Add(language); }
            if (dialog.Selection.OtherAudio) startInfo.ArgumentList.Add("-BridgeKeepOtherAudio");
            if (dialog.Selection.BestAudio) startInfo.ArgumentList.Add("-BridgeKeepBestAudio");
            if (dialog.Selection.RemoveSubtitles) startInfo.ArgumentList.Add("-BridgeRemoveAllSubtitles");
            if (dialog.Selection.KeepAllSubtitles) startInfo.ArgumentList.Add("-BridgeKeepAllSubtitles");
            if (subtitleLanguages.Count > 0) { startInfo.ArgumentList.Add("-BridgeProfileSubtitleLanguage"); foreach (var language in subtitleLanguages) startInfo.ArgumentList.Add(language); }
            if (dialog.Selection.OtherSubtitles) startInfo.ArgumentList.Add("-BridgeKeepOtherSubtitles");
            if (dialog.Selection.ConvertAudio) startInfo.ArgumentList.Add("-BridgeConvertAudio");
            startInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) startInfo.ArgumentList.Add(filePath);
            var result = await RunBridgeWithTaskProgressAsync<ConversionResponse>(startInfo);
            ActivityText.Text = $"Batch audio profile completed: {result.Converted} _fixed file(s) created.";
            OpenOutputFolderButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex) { ActivityText.Text = $"Batch media profile could not be completed: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

}
