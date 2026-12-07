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
    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var selected = GetActionSelection();
        if (selected.Count == 0) { ActivityText.Text = "Select one or more analyzed episodes to rename."; return; }
        var suggestedName = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(selected[0].FilePath), "(?i)[ ._-]*(s\\d{1,2}[ ._-]*e\\d{1,3}|\\d{1,2}x\\d{1,3}).*$", "").Replace('.', ' ').Replace('_', ' ').Trim();
        var optionsDialog = new ManualRenameWindow(string.IsNullOrWhiteSpace(suggestedName) ? "Serie" : suggestedName) { Owner = this };
        if (optionsDialog.ShowDialog() != true || optionsDialog.Options is null) return;
        if (optionsDialog.Options.Mode == RenameMode.Online) { await RenameWithOnlineProviderAsync(selected, optionsDialog.Options); return; }
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Creando vista previa de renombrado…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var previewInfo = MediaBridge.CreateRequest(script, "-BridgePreviewManualRename", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            previewInfo.ArgumentList.Add("-BridgeSeriesName"); previewInfo.ArgumentList.Add(optionsDialog.Options.SeriesName);
            previewInfo.ArgumentList.Add("-BridgeRenameFormat"); previewInfo.ArgumentList.Add(optionsDialog.Options.Format);
            previewInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) previewInfo.ArgumentList.Add(filePath);
            var preview = await MediaBridge.RunAsync<RenamePreviewResponse>(previewInfo);
            var entries = preview.Entries ?? [];
            SetAnalysisBusy(false);
            var previewDialog = new RenamePreviewWindow(entries) { Owner = this };
            if (previewDialog.ShowDialog() != true) { ActivityText.Text = "Renombrado cancelado: no se modificó ningún archivo."; return; }
            if (!entries.Any(entry => entry.Status == "Ready")) { ActivityText.Text = "No había nombres seguros para aplicar."; return; }
            var confirmation = MessageBox.Show("Solo se cambiarán los nombres marcados como listos. El vídeo no se recodifica y ningún archivo existente se sobrescribirá. ¿Continuar?", "Confirmar renombrado", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes) return;
            SetAnalysisBusy(true); ActivityText.Text = "Renombrando archivos…";
            var applyInfo = MediaBridge.CreateRequest(script, "-BridgeApplyManualRename", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            applyInfo.ArgumentList.Add("-BridgeSeriesName"); applyInfo.ArgumentList.Add(optionsDialog.Options.SeriesName);
            applyInfo.ArgumentList.Add("-BridgeRenameFormat"); applyInfo.ArgumentList.Add(optionsDialog.Options.Format);
            applyInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) applyInfo.ArgumentList.Add(filePath);
            var applied = await MediaBridge.RunAsync<RenameApplyResponse>(applyInfo);
            _allResults.Clear(); UpdateDashboard(); ApplyFilter();
            ActivityText.Text = $"Rename completed: {applied.Renamed} media file(s) and {applied.SidecarsRenamed} matching sidecar file(s). Analyze again to refresh the list.";
        }
        catch (Exception ex) { ActivityText.Text = $"No se han podido renombrar los episodios: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private async Task RenameWithOnlineProviderAsync(List<AnalysisItem> selected, ManualRenameOptions options)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = $"Buscando la serie en {options.Provider}…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var searchInfo = MediaBridge.CreateRequest(script, "-BridgeSearchOnlineSeries", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            searchInfo.ArgumentList.Add("-BridgeRenameProvider"); searchInfo.ArgumentList.Add(options.Provider);
            searchInfo.ArgumentList.Add("-BridgeSeriesName"); searchInfo.ArgumentList.Add(options.SeriesName);
            var search = await MediaBridge.RunAsync<TvmazeSearchResponse>(searchInfo);
            var shows = search.Shows ?? [];
            if (shows.Count == 0) { ActivityText.Text = $"{options.Provider} no encontró resultados. Puedes volver a usar el formato manual."; return; }
            SetAnalysisBusy(false);
            var picker = new TvmazeShowPickerWindow(shows, options.Provider) { Owner = this };
            if (picker.ShowDialog() != true || picker.SelectedShow is null) return;
            SetAnalysisBusy(true); ActivityText.Text = $"Cargando títulos de episodio desde {options.Provider}…";
            var previewInfo = MediaBridge.CreateRequest(script, "-BridgePreviewOnlineRename", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            previewInfo.ArgumentList.Add("-BridgeRenameProvider"); previewInfo.ArgumentList.Add(options.Provider);
            previewInfo.ArgumentList.Add("-BridgeProviderShowId"); previewInfo.ArgumentList.Add(picker.SelectedShow.Id);
            previewInfo.ArgumentList.Add("-BridgeSeriesName"); previewInfo.ArgumentList.Add(picker.SelectedShow.Name);
            previewInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var path in selected.Select(item => item.FilePath)) previewInfo.ArgumentList.Add(path);
            var preview = await MediaBridge.RunAsync<RenamePreviewResponse>(previewInfo);
            var entries = preview.Entries ?? [];
            SetAnalysisBusy(false);
            var previewDialog = new RenamePreviewWindow(entries) { Owner = this };
            if (previewDialog.ShowDialog() != true || !entries.Any(entry => entry.Status == "Ready")) return;
            var attribution = options.Provider == "TVmaze" ? " TVmaze se usa con atribución CC BY-SA." : "";
            var confirmation = MessageBox.Show($"Se aplicarán únicamente los nombres listos de la vista previa.{attribution} ¿Continuar?", $"Confirmar renombrado {options.Provider}", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes) return;
            SetAnalysisBusy(true); ActivityText.Text = $"Renombrando episodios con títulos de {options.Provider}…";
            var applyInfo = MediaBridge.CreateRequest(script, "-BridgeApplyOnlineRename", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            applyInfo.ArgumentList.Add("-BridgeRenameProvider"); applyInfo.ArgumentList.Add(options.Provider);
            applyInfo.ArgumentList.Add("-BridgeProviderShowId"); applyInfo.ArgumentList.Add(picker.SelectedShow.Id);
            applyInfo.ArgumentList.Add("-BridgeSeriesName"); applyInfo.ArgumentList.Add(picker.SelectedShow.Name);
            applyInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var path in selected.Select(item => item.FilePath)) applyInfo.ArgumentList.Add(path);
            var applied = await MediaBridge.RunAsync<RenameApplyResponse>(applyInfo);
            ActivityText.Text = $"Rename with {options.Provider} completed: {applied.Renamed} media file(s) and {applied.SidecarsRenamed} matching sidecar file(s). Analyze again to refresh the list.";
        }
        catch (Exception ex) { ActivityText.Text = $"No se ha podido usar {options.Provider} para renombrar: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

}
