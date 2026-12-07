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
    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null) { ActivityText.Text = "The Settings engine was not found."; return; }
        try
        {
            SetAnalysisBusy(true);
            ActivityText.Text = "Loading settings and tool diagnostics…";
            var folder = _selectedFolder ?? Directory.GetCurrentDirectory();
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var info = await MediaBridge.RunAsync<SettingsBridgeResponse>(MediaBridge.CreateRequest(script, "-BridgeGetSettings", folder, profileId, IncludeSubfoldersCheck.IsChecked == true));
            var dialog = new SettingsWindow(new SettingsInfo(info.FfmpegPath, info.FfprobePath, info.FfmpegDetected, info.FfprobeDetected, info.HasOpenSubtitlesApiKey, info.HasTmdbApiKey, info.HasTheTvdbApiKey, info.HasTheTvdbSubscriberPin, info.HasOmdbApiKey, info.PostConversionValidation)) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.Update is null) { ActivityText.Text = "Settings unchanged."; return; }
            var saveInfo = MediaBridge.CreateRequest(script, "-BridgeSaveSettings", folder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            saveInfo.ArgumentList.Add("-BridgeFfmpegPath"); saveInfo.ArgumentList.Add(dialog.Update.FfmpegPath);
            saveInfo.ArgumentList.Add("-BridgeFfprobePath"); saveInfo.ArgumentList.Add(dialog.Update.FfprobePath);
            saveInfo.ArgumentList.Add("-BridgeSetPostConversionValidation"); saveInfo.ArgumentList.Add("-BridgePostConversionValidation"); saveInfo.ArgumentList.Add(dialog.Update.PostConversionValidation ? "true" : "false");
            if (dialog.Update.ClearOpenSubtitlesApiKey) saveInfo.ArgumentList.Add("-BridgeClearOpenSubtitlesApiKey");
            else if (!string.IsNullOrWhiteSpace(dialog.Update.OpenSubtitlesApiKey)) { saveInfo.ArgumentList.Add("-BridgeSetOpenSubtitlesApiKey"); saveInfo.ArgumentList.Add("-BridgeOpenSubtitlesApiKey"); saveInfo.ArgumentList.Add(dialog.Update.OpenSubtitlesApiKey); }
            if (!string.IsNullOrWhiteSpace(dialog.Update.TmdbApiKey)) { saveInfo.ArgumentList.Add("-BridgeSetTmdbApiKey"); saveInfo.ArgumentList.Add("-BridgeTmdbApiKey"); saveInfo.ArgumentList.Add(dialog.Update.TmdbApiKey); }
            if (!string.IsNullOrWhiteSpace(dialog.Update.TheTvdbApiKey)) { saveInfo.ArgumentList.Add("-BridgeSetTheTvdbApiKey"); saveInfo.ArgumentList.Add("-BridgeTheTvdbApiKey"); saveInfo.ArgumentList.Add(dialog.Update.TheTvdbApiKey); }
            if (!string.IsNullOrWhiteSpace(dialog.Update.TheTvdbSubscriberPin)) { saveInfo.ArgumentList.Add("-BridgeSetTheTvdbSubscriberPin"); saveInfo.ArgumentList.Add("-BridgeTheTvdbSubscriberPin"); saveInfo.ArgumentList.Add(dialog.Update.TheTvdbSubscriberPin); }
            if (!string.IsNullOrWhiteSpace(dialog.Update.OmdbApiKey)) { saveInfo.ArgumentList.Add("-BridgeSetOmdbApiKey"); saveInfo.ArgumentList.Add("-BridgeOmdbApiKey"); saveInfo.ArgumentList.Add(dialog.Update.OmdbApiKey); }
            var saved = await MediaBridge.RunAsync<SettingsBridgeResponse>(saveInfo);
            ActivityText.Text = "Settings saved for this Windows user.";
            _ = RefreshToolsAsync(saved);
        }
        catch (Exception ex) { ActivityText.Text = $"Settings could not be saved: {ex.Message}"; }
        finally { SetAnalysisBusy(false); }
    }

}
