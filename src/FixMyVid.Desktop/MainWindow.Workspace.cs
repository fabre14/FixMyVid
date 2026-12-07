using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private readonly ObservableCollection<WorkspaceLogEntry> _workspaceLog = [];
    private WorkspaceArea _workspaceArea;
    private bool _workspaceReady;
    private int _toolRefresh;

    private void InitializeWorkspace()
    {
        WorkspaceLogList.ItemsSource = _workspaceLog;
        var activityProperty = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        activityProperty.AddValueChanged(ActivityText, RecordActivity);
        Closed += (_, _) => activityProperty.RemoveValueChanged(ActivityText, RecordActivity);
        Loaded += async (_, _) => await RefreshToolsAsync();
        _workspaceReady = true;
        RenderWorkspace();
    }

    private void WorkspaceNavigation_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_workspaceReady || WorkspaceNavigation.SelectedItem is not ListBoxItem { Tag: string tag } ||
            !Enum.TryParse(tag, out _workspaceArea)) return;
        RenderWorkspace();
    }

    private void RenderWorkspace()
    {
        var files = _workspaceArea is WorkspaceArea.Files or WorkspaceArea.Conversion or WorkspaceArea.Restoration;
        FileWorkspace.Visibility = FileInspector.Visibility = files ? Visibility.Visible : Visibility.Collapsed;
        InspectorColumn.Width = new GridLength(files ? 340 : 0);
        InspectorGap.Width = new GridLength(files ? 12 : 0);
        WorkspaceTitle.Text = _workspaceArea.ToString();
        InspectorTitle.Text = _workspaceArea switch
        {
            WorkspaceArea.Conversion => "Conversion settings",
            WorkspaceArea.Restoration => "Restoration source",
            _ => "Inspector"
        };
        QueueWorkspace.Visibility = _workspaceArea == WorkspaceArea.Queue ? Visibility.Visible : Visibility.Collapsed;
        LogWorkspace.Visibility = _workspaceArea == WorkspaceArea.Logs ? Visibility.Visible : Visibility.Collapsed;
        ConversionTools.Visibility = _workspaceArea == WorkspaceArea.Restoration ? Visibility.Collapsed : Visibility.Visible;
        RestorationButton.Visibility = _workspaceArea == WorkspaceArea.Conversion ? Visibility.Collapsed : Visibility.Visible;
        ConvertButton.Visibility = files ? Visibility.Visible : Visibility.Collapsed;
        UpdateQuickActions();
    }

    private void WorkspaceAction_Click(object sender, RoutedEventArgs e)
    {
        switch (_workspaceArea)
        {
            case WorkspaceArea.Files: Convert_Click(sender, e); break;
            case WorkspaceArea.Conversion: Conversion_Click(sender, e); break;
            case WorkspaceArea.Restoration: Restoration_Click(sender, e); break;
        }
    }

    private void RecordActivity(object? sender, EventArgs e)
    {
        var message = ActivityText.Text;
        if (string.IsNullOrWhiteSpace(message) || _workspaceLog.LastOrDefault()?.Message == message) return;
        var entry = new WorkspaceLogEntry(DateTime.Now, message);
        // Keep a single live progress entry per file, followed by its result.
        if (_workspaceLog.LastOrDefault() is { } previous && StudioWorkspace.IsSameProgress(previous.Message, message))
            _workspaceLog[^1] = entry;
        else
        {
            if (_workspaceLog.Count == 120) _workspaceLog.RemoveAt(0);
            _workspaceLog.Add(entry);
        }
        if (_workspaceArea == WorkspaceArea.Logs) WorkspaceLogList.ScrollIntoView(entry);
    }

    private void CopyLog_Click(object sender, RoutedEventArgs e)
    {
        if (_workspaceLog.Count == 0) return;
        try { Clipboard.SetText(string.Join(Environment.NewLine, _workspaceLog.Select(entry => $"{entry.Time:HH:mm:ss}  {entry.Message}"))); }
        catch (System.Runtime.InteropServices.ExternalException) { ActivityText.Text = "Could not copy the log."; }
    }

    private async Task RefreshToolsAsync(SettingsBridgeResponse? settings = null)
    {
        var refresh = ++_toolRefresh;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        ToolWorker.Text = StudioWorkspace.Workers();
        ToolFfmpeg.Text = ToolGpu.Text = "Checking…";
        try
        {
            if (settings is null && script is not null)
            {
                var request = MediaBridge.CreateRequest(script, "-BridgeGetSettings", _selectedFolder ?? Directory.GetCurrentDirectory(),
                    ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled", IncludeSubfoldersCheck.IsChecked == true);
                settings = await MediaBridge.RunAsync<SettingsBridgeResponse>(request);
            }
            if (!IsLoaded || refresh != _toolRefresh) return;
            ToolFfmpeg.Text = StudioWorkspace.HasFfmpeg(settings) ? "Ready" : "Check settings";
            var gpu = await StudioWorkspace.ProbeGpuAsync(settings);
            if (IsLoaded && refresh == _toolRefresh) ToolGpu.Text = gpu;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
        {
            if (!IsLoaded || refresh != _toolRefresh) return;
            if (ToolFfmpeg.Text == "Checking…") ToolFfmpeg.Text = "Check settings";
            ToolGpu.Text = "Unverified";
        }
    }
}
