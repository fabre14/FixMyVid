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
    private void UpdateQuickActions()
    {
        var selected = GetActionSelection();
        var targets = GetConversionTargets(selected, "RECOMMENDED");
        ActionButtons.IsEnabled = !_busy && selected.Count > 0;
        RestorationButton.IsEnabled = selected.Count == 1;
        SelectedCountText.Text = selected.Any(item => item.SelectedForAction) ? $"{selected.Count} marked" : "";
        ActionSummaryText.Text = targets.Count switch
        {
            0 => selected.Count == 0 ? "Select a video to see its actions." : "No automatic fix. Use the tools below for manual changes.",
            1 when targets[0].CanConvertDolbyVision => "Dolby Vision → HDR10. Reuses an HDR10 base when possible.",
            1 => targets[0].Action,
            _ => "Applies the recommended fix to each eligible video."
        };
        if (targets.Count > 0 && targets.Count < selected.Count)
            ActionSummaryText.Text += $" Applies to {targets.Count} of {selected.Count} selected videos.";
        ConvertButton.IsEnabled = PreviewButton.IsEnabled = !_busy && targets.Count > 0;
        ConvertButton.Content = targets.Count > 1 ? $"Recommended fix · {targets.Count} videos" : "Recommended fix";
    }

    private async void QuickPreview_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var targets = GetConversionTargets(GetActionSelection(), "RECOMMENDED");
        if (targets.Count > 0) await PreviewConversionAsync(targets, "RECOMMENDED", "18");
    }

    private async void Conversion_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_allResults.Count == 0)
        {
            ActivityText.Text = "Analyze a folder first. The application will calculate a safe action for each file.";
            return;
        }
        var selected = GetActionSelection();
        if (selected.Count == 0)
        {
            ActivityText.Text = "Select one or more files in the table. The Recommended action column and details panel show exactly what will happen.";
            FilesGrid.Focus();
            return;
        }
        await ShowConversionOptionsAsync(selected);
    }

    private async Task ShowConversionOptionsAsync(List<AnalysisItem> selected)
    {
        var hdrCount = selected.Count(item => item.CanToneMap);
        var dvCount = selected.Count(item => item.CanConvertDolbyVision);
        var dialog = new ConversionOptionsWindow(hdrCount > 0, selected.Any(item => item.Hdr10 || item.DolbyVision), hdrCount, selected.Count, dvCount) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (dialog.ConversionType == "CROP_BARS")
        {
            if (selected is [var item]) await OpenRestorationAsync(item, cropOnly: true);
            return;
        }
        if (dialog.ConversionType == "NORMALIZE_R128")
        {
            if (selected is [var item]) await OpenRestorationAsync(item, loudnessOnly: true);
            return;
        }
        var targets = GetConversionTargets(selected, dialog.ConversionType);
        if (targets.Count == 0) { ActivityText.Text = "There is no automatic recommended action for those files. Choose a manual action or use Media tracks."; return; }
        if (dialog.PreviewOnly) { await PreviewConversionAsync(targets, dialog.ConversionType, dialog.DolbyQuality); return; }
        await ConvertSelectedAsync(targets, dialog.ConversionType, dialog.DolbyQuality);
    }

    private static List<AnalysisItem> GetConversionTargets(List<AnalysisItem> selected, string? type) =>
        type is "DOVI_HDR10" or "DOVI_SDR" ? selected.Where(item => item.CanConvertDolbyVision).ToList() :
        type?.StartsWith("HDR10_SDR", StringComparison.Ordinal) == true ? selected.Where(item => item.CanToneMap).ToList() :
        type == "RECOMMENDED" ? selected.Where(item => item.CanConvertDolbyVision || (item.HasSafeAutomaticConversion &&
            (!item.Hdr10 || item.SelectedConversionType is not ("VIDEO" or "VIDEO_NO_SUBS")))).ToList() :
        string.IsNullOrWhiteSpace(type) ? selected.Where(item => item.HasSafeAutomaticConversion).ToList() : selected;

    private async Task PreviewConversionAsync(List<AnalysisItem> selected, string? manualConversionType, string dolbyQuality)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Preparing the FFmpeg plan preview…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var startInfo = MediaBridge.CreateRequest(script, "-BridgePreviewConvert", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            if (!string.IsNullOrWhiteSpace(manualConversionType)) { startInfo.ArgumentList.Add("-BridgeConversionType"); startInfo.ArgumentList.Add(manualConversionType); }
            if (manualConversionType is "DOVI_HDR10" or "DOVI_SDR" or "RECOMMENDED") { startInfo.ArgumentList.Add("-BridgeDolbyQuality"); startInfo.ArgumentList.Add(dolbyQuality); }
            startInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var path in selected.Select(item => item.FilePath)) startInfo.ArgumentList.Add(path);
            var preview = await MediaBridge.RunAsync<ConversionPreviewResponse>(startInfo);
            SetAnalysisBusy(false);
            new ConversionPreviewWindow(preview.Plans ?? []) { Owner = this }.ShowDialog();
            ActivityText.Text = "Preview generated. No command was run.";
        }
        catch (Exception ex) { ActivityText.Text = $"The preview could not be generated: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

}
