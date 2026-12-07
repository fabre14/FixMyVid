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
            var (engine, media) = await RestorationWorkspace.InspectSourceAsync(script, _selectedFolder,
                ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled", IncludeSubfoldersCheck.IsChecked == true,
                item, !loudnessOnly, new Progress<string>(message => ActivityText.Text = message));
            SetAnalysisBusy(false);
            ActivityText.Text = "Ready";
            new RestorationWindow(item.FilePath, engine, media, cropOnly, loudnessOnly)
            {
                Owner = this,
                ActivityReported = message => ActivityText.Text = message
            }.ShowDialog();
            ToolWorker.Text = StudioWorkspace.Workers();
        }
        catch (Exception ex) { ActivityText.Text = $"Restoration could not open: {ex.Message}"; }
        finally { SetAnalysisBusy(false); }
    }
}
