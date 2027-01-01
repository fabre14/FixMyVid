using System.IO;
using System.Windows;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasInlineTool) return;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null) { ActivityText.Text = "The Settings engine was not found."; return; }
        try
        {
            SetAnalysisBusy(true);
            ActivityText.Text = "Loading settings and tool diagnostics…";
            var folder = _selectedFolder ?? Directory.GetCurrentDirectory();
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var info = await MediaBridge.RunAsync<SettingsBridgeResponse>(MediaBridge.CreateRequest(script, "-BridgeGetSettings", folder, profileId, IncludeSubfoldersCheck.IsChecked == true));
            var dialog = new SettingsWindow(new SettingsInfo(info.FfmpegPath, info.FfprobePath, info.FfmpegDetected,
                info.FfprobeDetected, info.PostConversionValidation, _preferences.QueueByDefault, _queue?.Snapshot.Limit, _preferences.EffectiveWebMargin, _preferences.ExportFolder)) { Owner = this };
            SettingsVisible = true;
            var accepted = dialog.ShowDialog();
            SettingsVisible = false;
            if (accepted != true || dialog.Update is null) { ActivityText.Text = "Settings unchanged."; return; }
            var saveInfo = MediaBridge.CreateRequest(script, "-BridgeSaveSettings", folder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            saveInfo.ArgumentList.Add("-BridgeFfmpegPath"); saveInfo.ArgumentList.Add(dialog.Update.FfmpegPath);
            saveInfo.ArgumentList.Add("-BridgeFfprobePath"); saveInfo.ArgumentList.Add(dialog.Update.FfprobePath);
            saveInfo.ArgumentList.Add("-BridgeSetPostConversionValidation"); saveInfo.ArgumentList.Add("-BridgePostConversionValidation"); saveInfo.ArgumentList.Add(dialog.Update.PostConversionValidation ? "true" : "false");
            var saved = await MediaBridge.RunAsync<SettingsBridgeResponse>(saveInfo);
            if (dialog.Update.QueueLimit is { } limit && _queue?.Snapshot.Limit != limit) _queue?.SetLimit(limit);
            SaveUiPreferences(_preferences with { QueueByDefault = dialog.Update.QueueByDefault,
                WebMarginPercent = dialog.Update.WebMarginPercent, ExportFolder = dialog.Update.ExportFolder });
            if (!string.Equals(info.FfmpegDetected, saved.FfmpegDetected, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(info.FfprobeDetected, saved.FfprobeDetected, StringComparison.OrdinalIgnoreCase))
            {
                _webEditor = null;
                _segmentEditor = null;
            }
            if (_webEditor is not null) _webEditor.SafetyMarginPercent = _preferences.EffectiveWebMargin;
            UpdateQuickActions();
            DispatchMode.SelectedIndex = _preferences.QueueByDefault ? 1 : 0;
            _sourceInspection?.Cancel();
            _restoreSetups.Clear();
            ActivityText.Text = "Settings saved for this Windows user.";
            _ = RefreshToolsAsync(saved);
        }
        catch (Exception ex) { ActivityText.Text = $"Settings could not be saved: {ex.Message}"; }
        finally { SettingsVisible=false; SetAnalysisBusy(false); }
    }

}
