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
    private async void Subtitles_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasInlineTool) return;
        var selected = GetActionSelection();
        if (selected.Count == 0) { ActivityText.Text = "Select one or more analyzed videos to use subtitle tools."; return; }
        var actionDialog = new SubtitlesPanel { AccessKey = AccessSubtitleKeyAsync };
        if (!await ShowInlineToolAsync(actionDialog) || actionDialog.Action is null) return;
        switch (actionDialog.Action)
        {
            case SubtitleAction.EmbedSingle: await EmbedSingleSrtAsync(selected); break;
            case SubtitleAction.EmbedBatch: await EmbedBatchSrtsAsync(selected); break;
            case SubtitleAction.Extract: await ExtractSubtitlesAsync(selected); break;
            case SubtitleAction.SearchOpenSubtitles: await SearchOpenSubtitlesAsync(selected, actionDialog.SearchLanguage); break;
        }
    }

    private async Task<bool> AccessSubtitleKeyAsync(string? value)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1") ?? throw new InvalidOperationException();
        var request = MediaBridge.CreateRequest(script, value is null ? "-BridgeGetSettings" : "-BridgeSaveSettings",
            _selectedFolder ?? Directory.GetCurrentDirectory(), CurrentProfile, false);
        if (value is "")
            request.ArgumentList.Add("-BridgeClearOpenSubtitlesApiKey");
        else if (value is not null)
        {
            request.ArgumentList.Add("-BridgeSetOpenSubtitlesApiKey");
            request.ArgumentList.Add("-BridgeOpenSubtitlesApiKey");
            request.ArgumentList.Add(value);
        }
        var result = await MediaBridge.RunAsync<SettingsBridgeResponse>(request);
        if (value is not null && result.HasOpenSubtitlesApiKey != (value.Length > 0))
            throw new InvalidOperationException();
        return result.HasOpenSubtitlesApiKey;
    }

    private async Task SearchOpenSubtitlesAsync(List<AnalysisItem> selected, string language)
    {
        if (selected.Count != 1)
        {
            const string message = "OpenSubtitles searches one video at a time. Select exactly one file, then try again.";
            ActivityText.Text = message;
            return;
        }
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Searching OpenSubtitles for SRT files…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var searchInfo = MediaBridge.CreateRequest(script, "-BridgeSearchOpenSubtitles", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            searchInfo.ArgumentList.Add("-BridgeSearchLanguage"); searchInfo.ArgumentList.Add(language);
            searchInfo.ArgumentList.Add("-BridgeFilePath"); searchInfo.ArgumentList.Add(selected[0].FilePath);
            var search = await MediaBridge.RunAsync<OpenSubtitlesSearchResponse>(searchInfo);
            var results = search.Results ?? [];
            if (results.Count == 0) { ActivityText.Text = "OpenSubtitles returned no SRT results for this language."; return; }
            var dialog = new OpenSubtitlesResultsPanel(results);
            SetAnalysisBusy(false);
            if (!await ShowInlineToolAsync(dialog) || dialog.SelectedResult is null) return;
            var result = dialog.SelectedResult;
            var confirmation = await ChooseInlineAsync("Download subtitle", "The SRT will be saved beside the video.", "Download");
            if (confirmation != MessageBoxResult.Yes) return;
            SetAnalysisBusy(true); ActivityText.Text = "Downloading selected SRT…";
            var downloadInfo = MediaBridge.CreateRequest(script, "-BridgeDownloadOpenSubtitle", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            downloadInfo.ArgumentList.Add("-BridgeSearchLanguage"); downloadInfo.ArgumentList.Add(language);
            downloadInfo.ArgumentList.Add("-BridgeSubtitleFileId"); downloadInfo.ArgumentList.Add(result.FileId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (result.Forced) downloadInfo.ArgumentList.Add("-BridgeSubtitleForced"); if (result.HearingImpaired) downloadInfo.ArgumentList.Add("-BridgeSubtitleHearingImpaired");
            downloadInfo.ArgumentList.Add("-BridgeFilePath"); downloadInfo.ArgumentList.Add(selected[0].FilePath);
            var download = await MediaBridge.RunAsync<OpenSubtitlesDownloadResponse>(downloadInfo);
            SetAnalysisBusy(false);
            var embed = await ChooseInlineAsync("Subtitle downloaded", $"SRT saved to {download.OutputPath}", "Embed in video", "Keep external");
            if (embed != MessageBoxResult.Yes) { ActivityText.Text = "SRT saved beside the video. The original video was not changed."; return; }
            var replace = await ChooseInlineAsync("Embed subtitles", "Choose which subtitle tracks to keep in the new copy.", "Replace existing", "Keep existing");
            if (replace == MessageBoxResult.Cancel) return;
            SetAnalysisBusy(true); ActivityText.Text = "Embedding downloaded SRT…";
            var embedInfo = MediaBridge.CreateRequest(script, "-BridgeEmbedSrt", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            embedInfo.ArgumentList.Add("-BridgeSrtPath"); embedInfo.ArgumentList.Add(download.OutputPath);
            embedInfo.ArgumentList.Add("-BridgeSubtitleLanguage"); embedInfo.ArgumentList.Add(language == "es" ? "spa" : language);
            if (replace == MessageBoxResult.Yes) embedInfo.ArgumentList.Add("-BridgeReplaceAllSubtitles");
            embedInfo.ArgumentList.Add("-BridgeFilePath"); embedInfo.ArgumentList.Add(selected[0].FilePath);
            var embedded = await RunBridgeWithTaskProgressAsync<SubtitleResponse>(embedInfo);
            ActivityText.Text = "SRT downloaded and embedded in a new _fixed file. The original remains unchanged.";
        }
        catch (Exception ex)
        {
            var message = $"OpenSubtitles search could not be completed: {ex.Message}";
            ActivityText.Text = message;
        }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private async Task EmbedSingleSrtAsync(List<AnalysisItem> selected)
    {
        if (selected.Count != 1) { ActivityText.Text = "Embed SRT to single file requires exactly one selected video."; return; }
        var picker = new OpenFileDialog { Title = "Choose an SRT file", Filter = "SRT subtitles (*.srt)|*.srt" };
        if (picker.ShowDialog(this) != true) return;
        var replace = await ChooseInlineAsync("Embed subtitles", "Choose which subtitle tracks to keep in the new copy.", "Replace existing", "Keep existing");
        if (replace == MessageBoxResult.Cancel) return;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Embedding SRT…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var startInfo = MediaBridge.CreateRequest(script, "-BridgeEmbedSrt", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            startInfo.ArgumentList.Add("-BridgeSrtPath"); startInfo.ArgumentList.Add(picker.FileName);
            startInfo.ArgumentList.Add("-BridgeSubtitleLanguage"); startInfo.ArgumentList.Add("spa");
            if (replace == MessageBoxResult.Yes) startInfo.ArgumentList.Add("-BridgeReplaceAllSubtitles");
            startInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) startInfo.ArgumentList.Add(filePath);
            var result = await RunBridgeWithTaskProgressAsync<SubtitleResponse>(startInfo);
            ActivityText.Text = $"SRT embedded in {result.Completed} video. The original remains unchanged.";
        }
        catch (Exception ex) { ActivityText.Text = $"SRT could not be embedded: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private async Task EmbedBatchSrtsAsync(List<AnalysisItem> selected)
    {
        var folderPicker = new OpenFolderDialog { Title = "Choose the folder containing this season's SRT files" };
        if (folderPicker.ShowDialog(this) != true) return;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Matching SRT files by name and episode…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var previewInfo = MediaBridge.CreateRequest(script, "-BridgeMatchSrtBatch", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            previewInfo.ArgumentList.Add("-BridgeSrtFolder"); previewInfo.ArgumentList.Add(folderPicker.FolderName);
            previewInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) previewInfo.ArgumentList.Add(filePath);
            var preview = await MediaBridge.RunAsync<BatchMatchResponse>(previewInfo);
            var matches = preview.Matches ?? [];
            var matched = matches.Where(match => !string.IsNullOrWhiteSpace(match.SrtPath)).ToList();
            var previewLines = matches.Take(12).Select(match => $"{match.RelativePath}: {match.Status}");
            var suffix = matches.Count > 12 ? $"\n… and {matches.Count - 12} more." : "";
            SetAnalysisBusy(false);
            var confirmation = await ChooseInlineAsync("Batch embedding preview",
                $"Safe matches: {matched.Count} of {selected.Count}.\n\n{string.Join("\n", previewLines)}{suffix}", "Continue");
            if (confirmation != MessageBoxResult.Yes) { ActivityText.Text = "Batch embedding cancelled. No files were changed."; return; }
            if (matched.Count == 0) { ActivityText.Text = "There are no safe SRT matches to embed."; return; }
            var replace = await ChooseInlineAsync("Embed subtitles", "Choose which subtitle tracks to keep in the new copy.", "Replace existing", "Keep existing");
            if (replace == MessageBoxResult.Cancel) return;
            SetAnalysisBusy(true); ActivityText.Text = $"Embedding SRT files in {matched.Count} video(s)…";
            var applyInfo = MediaBridge.CreateRequest(script, "-BridgeEmbedSrtBatch", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            applyInfo.ArgumentList.Add("-BridgeSrtFolder"); applyInfo.ArgumentList.Add(folderPicker.FolderName);
            applyInfo.ArgumentList.Add("-BridgeSubtitleLanguage"); applyInfo.ArgumentList.Add("spa");
            if (replace == MessageBoxResult.Yes) applyInfo.ArgumentList.Add("-BridgeReplaceAllSubtitles");
            applyInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) applyInfo.ArgumentList.Add(filePath);
            var result = await RunBridgeWithTaskProgressAsync<BatchSubtitleResponse>(applyInfo);
            ActivityText.Text = $"SRT files embedded in {result.Completed} video(s); {result.Skipped} were skipped because no safe match was found.";
        }
        catch (Exception ex) { ActivityText.Text = $"Batch SRT embedding could not be completed: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private async Task ExtractSubtitlesAsync(List<AnalysisItem> selected)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Reading subtitle tracks from the reference file…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var inspect = await RunTrackInspectionAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true, selected[0].FilePath);
            var tracks = (inspect.Items ?? []).Where(track => track.Type == "subtitle").Select(track => new TrackOption(track.Position, track.Label)).ToList();
            if (tracks.Count == 0) { ActivityText.Text = "The reference file has no subtitle tracks."; return; }
            var dialog = new SubtitleExtractPanel(tracks);
            SetAnalysisBusy(false);
            if (!await ShowInlineToolAsync(dialog) || dialog.Selection is null) return;
            SetAnalysisBusy(true); ActivityText.Text = "Extracting subtitles…";
            var startInfo = MediaBridge.CreateRequest(script, "-BridgeExtractSubtitles", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            MediaBridge.AddPositions(startInfo, "-BridgeSubtitlePosition", dialog.Selection.Positions);
            if (dialog.Selection.ConvertToSrt) startInfo.ArgumentList.Add("-BridgeConvertSubtitlesToSrt");
            startInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) startInfo.ArgumentList.Add(filePath);
            var result = await RunBridgeWithTaskProgressAsync<SubtitleResponse>(startInfo);
            ActivityText.Text = $"Extraction completed: {result.Completed} subtitle file(s) were created beside the videos.";
        }
        catch (Exception ex) { ActivityText.Text = $"Subtitles could not be extracted: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

}
