using System.Windows;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private void UpdateQuickActions()
    {
        var selected = GetActionSelection();
        var state = ConversionWorkspace.QuickActions(selected, _busy);
        ActionButtons.IsEnabled = state.HasSelection;
        RestorationButton.IsEnabled = state.SingleFile;
        SelectedCountText.Text = state.CountLabel;
        ActionSummaryText.Text = state.Summary;
        PreviewButton.IsEnabled = state.CanFix;
        var action = StudioWorkspace.Action(_workspaceArea, state, _busy);
        ConvertButton.IsEnabled = action.Enabled;
        ConvertButton.Content = action.Label;
        OutputLocationText.Text = $"Output · {StudioWorkspace.OutputFolder(_workspaceArea, selected, _selectedFolder) ?? "—"}";
    }

    private async void QuickPreview_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var targets = ConversionWorkspace.GetTargets(GetActionSelection(), "RECOMMENDED");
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
        var dialog = new ConversionOptionsWindow(ConversionScope.FromFiles(selected)) { Owner = this };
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
        var targets = ConversionWorkspace.GetTargets(selected, dialog.ConversionType);
        if (targets.Count == 0) { ActivityText.Text = "There is no automatic recommended action for those files. Choose a manual action or use Media tracks."; return; }
        if (dialog.PreviewOnly) { await PreviewConversionAsync(targets, dialog.ConversionType, dialog.DolbyQuality); return; }
        await ConvertSelectedAsync(targets, dialog.ConversionType, dialog.DolbyQuality);
    }

    private async Task PreviewConversionAsync(List<AnalysisItem> selected, string? manualConversionType, string dolbyQuality)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Preparing the FFmpeg plan preview…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var startInfo = ConversionWorkspace.PrepareConversion(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true,
                selected, manualConversionType, dolbyQuality, preview: true);
            var preview = await MediaBridge.RunAsync<ConversionPreviewResponse>(startInfo);
            SetAnalysisBusy(false);
            new ConversionPreviewWindow(preview.Plans ?? []) { Owner = this }.ShowDialog();
            ActivityText.Text = "Preview generated. No command was run.";
        }
        catch (Exception ex) { ActivityText.Text = $"The preview could not be generated: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

}
