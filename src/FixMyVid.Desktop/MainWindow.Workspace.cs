using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private readonly ObservableCollection<WorkspaceLogEntry> _workspaceLog = [];
    private WorkspaceArea _workspaceArea = WorkspaceArea.Conversion;
    private bool _workspaceReady;
    private int _toolRefresh;

    private void InitializeWorkspace()
    {
        WorkspaceLogList.ItemsSource = _workspaceLog;
        var activityProperty = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        activityProperty.AddValueChanged(ActivityText, RecordActivity);
        Closed += (_, _) => activityProperty.RemoveValueChanged(ActivityText, RecordActivity);
        Loaded += async (_, _) => await RefreshToolsAsync();
        Loaded += async (_, _) => await RefreshHardwareAsync();
        InitializeEditors();
        _workspaceReady = true;
        RenderWorkspace();
    }

    private void WorkspaceNavigation_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_workspaceReady || WorkspaceNavigation.SelectedItem is not ListBoxItem { Tag: string tag } ||
            !Enum.TryParse(tag, out _workspaceArea)) return;
        RenderWorkspace();
    }

    private void NavigateTo(WorkspaceArea area)
    {
        foreach (ListBoxItem item in WorkspaceNavigation.Items)
            if (Equals(item.Tag, area.ToString())) { WorkspaceNavigation.SelectedItem = item; break; }
    }

    private void RenderWorkspace()
    {
        ClearOutput();
        var files = _workspaceArea is WorkspaceArea.Conversion or WorkspaceArea.Restoration or WorkspaceArea.Split or WorkspaceArea.WebExport;
        var showingTool = InlineToolPane.Visibility == Visibility.Visible;
        FileWorkspace.Visibility = FileInspector.Visibility = files && !showingTool ? Visibility.Visible : Visibility.Collapsed;
        InspectorColumn.Width = new GridLength(files && !showingTool ? 266 : 0);
        InspectorGap.Width = new GridLength(files && !showingTool ? 12 : 0);
        WorkspaceTitle.Text = _workspaceArea == WorkspaceArea.Restoration ? "Restoration library" : "Video library";
        InspectorTitle.Text = _workspaceArea == WorkspaceArea.Split ? "Split source" : "Source";
        QueueWorkspace.Visibility = _workspaceArea == WorkspaceArea.Queue && !showingTool ? Visibility.Visible : Visibility.Collapsed;
        if (QueueWorkspace.Visibility == Visibility.Visible) RenderQueue();
        LogWorkspace.Visibility = _workspaceArea == WorkspaceArea.Logs && !showingTool ? Visibility.Visible : Visibility.Collapsed;
        ContextTools.Visibility = _workspaceArea == WorkspaceArea.Conversion && !showingTool ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceContext.Text = _workspaceArea switch
        {
            WorkspaceArea.Restoration => "Video and audio restoration · one source at a time",
            WorkspaceArea.Split => "Set In and Out, or export marked chapters and scenes.",
            WorkspaceArea.WebExport => "Choose a destination profile or set a custom size.",
            WorkspaceArea.Queue => "Set order, retry jobs or pause dispatch",
            WorkspaceArea.Logs => "Activity from this session",
            _ => ""
        };
        ConvertButton.Visibility = DispatchMode.Visibility = files && !showingTool ? Visibility.Visible : Visibility.Collapsed;
        UpdateQuickActions();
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
