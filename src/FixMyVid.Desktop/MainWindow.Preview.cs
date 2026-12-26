using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private readonly ConversionEditor _conversionEditor = new();
    private readonly DockPanel _conversionSetup = new();
    private readonly ContentControl _specializedSetup = new();

    private void InitializeEditors()
    {
        DockPanel.SetDock(_conversionEditor, Dock.Top);
        _conversionSetup.Children.Add(_conversionEditor);
        _conversionSetup.Children.Add(_specializedSetup);
        _conversionEditor.OptionsChanged = UpdateQuickActions;
        _conversionEditor.PreviewRequested = async () => await PreviewConversionAsync();
        _conversionEditor.WorkflowRequested = capture => OpenWorkflow(GetActionSelection(), () =>
            capture() is { } preset ? preset with { Profile = CurrentProfile } : null, JobKind.Conversion);
        DispatchMode.SelectedIndex = _preferences.QueueByDefault ? 1 : 0;
    }

    private string CurrentProfile => ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
    private bool UseQueue => DispatchMode.SelectedIndex == 1;

    private void DispatchMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_workspaceReady) UpdatePrimaryAction();
    }

    private void UpdateQuickActions()
    {
        if (!_workspaceReady) return;
        var batch = CurrentSelection;
        UpdateBatchNotice(batch);
        var selection = batch.Targets;
        _conversionEditor.SetFiles(selection);
        var conversion = _workspaceArea == WorkspaceArea.Conversion;
        _conversionEditor.UpdateScope(ConversionScope.FromFiles(selection));
        var specialized = conversion ? _conversionEditor.SelectedAction switch
        {
            "CROP_BARS" => RestoreSetup.Crop,
            "NORMALIZE_R128" => RestoreSetup.Loudness,
            _ => (RestoreSetup?)null
        } : _workspaceArea == WorkspaceArea.Restoration ? RestoreSetup.Restoration : null;
        if (specialized is null) _sourceInspection?.Cancel();
        var setup = specialized is { } mode ? RestorationSetup(selection, mode) : null;

        var split = _workspaceArea == WorkspaceArea.Split;
        var specializedContent = conversion ? setup : null;
        if (!ReferenceEquals(_specializedSetup.Content, specializedContent)) _specializedSetup.Content = specializedContent;
        FrameworkElement? editor = split
            ? selection is [var source] ? GetSegmentEditor(source) : new TextBlock { Text = "Select one video to cut or split.", Margin = new Thickness(12) }
            : _workspaceArea == WorkspaceArea.WebExport
                ? selection is [var webSource] ? GetWebEditor(webSource) : new TextBlock { Text = "Select one video to export.", Margin = new Thickness(12) }
                : conversion ? _conversionSetup : setup;
        if (!ReferenceEquals(EditorHost.Content, editor)) EditorHost.Content = editor;
        _specializedSetup.Visibility = specializedContent is null ? Visibility.Collapsed : Visibility.Visible;

        var type = _conversionEditor.ConversionType;
        var enabled = !_busy && selection.Count > 0;
        var targets = ConversionWorkspace.GetTargets(selection, type);
        _conversionEditor.IsEnabled = enabled;
        ContextTools.IsEnabled = enabled && !HasInlineTool;
        _conversionEditor.UpdateAvailability(!_busy && targets.Count > 0,
            !_busy && _automationStore is not null, type == "RECOMMENDED" ? ConversionWorkspace.Summary(selection.Count, targets) : null);
        var webExport = _workspaceArea == WorkspaceArea.WebExport;
        var output = specialized is not null || split || webExport
            ? ((split || webExport) && selection.Count == 1 ? _preferences.ExportFolder : null)
                ?? StudioWorkspace.OutputFolder(WorkspaceArea.Split, selection, _selectedFolder)
            : StudioWorkspace.OutputFolder(_workspaceArea, selection, _selectedFolder);
        RenderPlan(batch, selection, targets, type, output);
        ApplyWorkspaceLayout();
        RenderPrimaryAction(selection.Count, targets.Count);
    }

    private RestorationEditor? ActiveRestoration => _workspaceArea switch
    {
        WorkspaceArea.Restoration => EditorHost.Content as RestorationEditor,
        WorkspaceArea.Conversion => _specializedSetup.Content as RestorationEditor,
        _ => null
    };

    private void UpdatePrimaryAction()
    {
        if (!_workspaceReady) return;
        var selection = GetActionSelection();
        RenderPrimaryAction(selection.Count, ConversionWorkspace.GetTargets(selection, _conversionEditor.ConversionType).Count);
    }

    private void RenderPrimaryAction(int selected, int targets)
    {
        var canRun = ActiveRestoration?.CanRun ??
            (_workspaceArea == WorkspaceArea.Conversion && !_conversionEditor.IsSpecialized &&
                targets > 0);
        var sceneCopy = _workspaceArea == WorkspaceArea.Conversion && _conversionEditor.CreatesSceneChapters;
        if (ActiveWebEditor is { } web) canRun = web.Request is not null;
        if (sceneCopy) canRun = selected == 1;
        ConvertButton.IsEnabled = !_busy && !HasInlineTool && canRun && (sceneCopy || !UseQueue || _queue is not null);
        ConvertButton.Content = UseQueue && !sceneCopy ? "Add to queue" : _workspaceArea switch
        {
            WorkspaceArea.Restoration => "Restore video",
            WorkspaceArea.WebExport => "Export video",
            _ when sceneCopy => "Create chapters",
            _ when targets == 0 && _conversionEditor.ConversionType == "RECOMMENDED" => "No automatic fix",
            _ => targets > 1 ? $"Create {targets} copies" : "Create copy"
        };
        if (ActiveSegments is { } segments)
        {
            var queued = UseQueue || segments.SelectedPreset is not null;
            ConvertButton.IsEnabled = !_busy && segments.ExportSelection.Length > 0 && (!queued || _queue is not null);
            ConvertButton.Content = queued ? "Add to queue" : segments.ExportSelection.Length > 1 ? "Export clips" : "Export clip";
        }
        DispatchMode.Visibility = ActiveSegments?.SelectedPreset is null && !sceneCopy ? Visibility.Visible : Visibility.Collapsed;
        DispatchMode.IsEnabled = !_busy && !HasInlineTool;
    }

    private async void WorkspaceAction_Click(object sender, RoutedEventArgs e)
    {
        if (!ConvertButton.IsEnabled) return;
        ClearOutput();
        if (ActiveWebEditor is { Request: { } options } web)
        {
            await RunWebExportAsync(web, options);
            return;
        }
        if (ActiveSegments is { } segments)
        {
            await RunSegmentsAsync(segments);
            return;
        }
        if (ActiveRestoration is { } restoration)
        {
            if (UseQueue) restoration.Enqueue();
            else await restoration.RunFullAsync();
            return;
        }
        if (_workspaceArea != WorkspaceArea.Conversion || _selectedFolder is not { } folder) return;
        var type = _conversionEditor.ConversionType;
        if (_conversionEditor.CreatesSceneChapters)
        {
            if (GetActionSelection() is [var item]) await CreateSceneChaptersAsync(item, folder);
            return;
        }
        var quality = _conversionEditor.DolbyQuality;
        var targets = ConversionWorkspace.GetTargets(GetActionSelection(), type);
        if (targets.Count == 0) return;
        if (UseQueue)
            Enqueue(targets.Select(item => new QueueRecipe(JobKind.Conversion, item.FilePath, folder, CurrentProfile,
                IncludeSubfoldersCheck.IsChecked == true, Conversion: type, Quality: quality, Tracks: item.PendingTracks, Extras: item.Extras)));
        else
            await ConvertSelectedAsync(targets, type, quality);
    }

    private async Task PreviewConversionAsync()
    {
        var selected = ConversionWorkspace.GetTargets(GetActionSelection(), _conversionEditor.ConversionType);
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (_busy || selected.Count == 0 || script is null || _selectedFolder is not { } folder) return;
        ConversionPreviewResponse preview;
        try
        {
            SetAnalysisBusy(true);
            ActivityText.Text = "Preparing the FFmpeg plan preview…";
            var startInfo = ConversionWorkspace.PrepareConversion(script, folder, CurrentProfile, IncludeSubfoldersCheck.IsChecked == true,
                selected, _conversionEditor.ConversionType, _conversionEditor.DolbyQuality, preview: true);
            preview = await MediaBridge.RunAsync<ConversionPreviewResponse>(startInfo);
            ActivityText.Text = "Preview generated.";
        }
        catch (Exception ex) { ActivityText.Text = $"The preview could not be generated: {ex.Message}"; return; }
        finally { SetAnalysisBusy(false); }
        await ShowInlineToolAsync(new ConversionPreviewPanel(preview.Plans ?? []));
    }
}
