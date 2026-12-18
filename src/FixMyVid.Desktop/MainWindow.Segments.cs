using System.IO;
using System.Windows;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private AnalysisItem? _segmentSource;
    private SegmentEditor? _segmentEditor;
    private SegmentEditor? ActiveSegments => _workspaceArea == WorkspaceArea.Split ? EditorHost.Content as SegmentEditor : null;

    private SegmentEditor GetSegmentEditor(AnalysisItem source)
    {
        if (_segmentSource == source && _segmentEditor is not null) return _segmentEditor;
        _segmentSource = source;
        var editor = new SegmentEditor(source.FilePath, _automation.Presets);
        _segmentEditor = editor;
        editor.Changed += UpdatePrimaryAction;
        editor.AnalyzeRequested = async () => await AnalyzeSegmentsAsync(editor);
        editor.ModeRequested = async () => await LoadSplitModeAsync(editor);
        Dispatcher.BeginInvoke(async () =>
        {
            if (ReferenceEquals(ActiveSegments, editor)) await LoadSplitModeAsync(editor);
            if (!editor.HasDuration && !editor.HasSceneResults && ReferenceEquals(_segmentEditor, editor)) _segmentEditor = null;
        });
        return editor;
    }

    private Task LoadSplitModeAsync(SegmentEditor editor)
    {
        if (!editor.Manual) return editor.HasSceneResults ? Task.CompletedTask : AnalyzeSegmentsAsync(editor);
        if (editor.HasDuration) return Task.CompletedTask;
        return WithSegmentEngineAsync(editor, async (engine, token) =>
        {
            editor.FrameRequested = (seconds, previewToken) => engine.ReadSplitFrameAsync(editor.Source, seconds, previewToken);
            editor.SetDuration((await engine.InspectAsync(editor.Source, token)).Duration);
        });
    }

    private Task AnalyzeSegmentsAsync(SegmentEditor editor) => WithSegmentEngineAsync(editor, async (engine, token) =>
    {
        editor.SetSegments([]);
        editor.Report("Looking for chapters or scene changes…");
        var ranges = await engine.AnalyzeSegmentsAsync(editor.Source, editor.ScenesOnly, token);
        editor.SetSegments(ranges);
        editor.Report(ranges.Length == 0 ? "No chapters or scene cuts found." :
            $"{ranges.Length} {(ranges[0].Chapter ? "chapters" : "scenes")} · Copy starts at a keyframe within each range.");
    });

    private Task RunSegmentsAsync(SegmentEditor editor)
    {
        var selected = editor.ExportSelection;
        var folder = Path.GetDirectoryName(editor.Source)!;
        var destination = _preferences.ExportFolder ?? folder;
        if (!Directory.Exists(destination))
        {
            editor.Report("Output folder unavailable. Choose a folder in Settings.");
            return Task.CompletedTask;
        }
        if (UseQueue || editor.SelectedPreset is not null)
        {
            Enqueue(selected.Select(segment => new QueueRecipe(JobKind.Segment, editor.Source, folder, CurrentProfile, false,
                Destination: destination, Preset: editor.SelectedPreset, Segment: segment)));
            return Task.CompletedTask;
        }
        if (_queue?.HasActive == true)
        {
            editor.Report("Wait for active jobs or select Add to queue.");
            return Task.CompletedTask;
        }
        return WithSegmentEngineAsync(editor, async (engine, token) =>
        {
            RequireIdleQueue();
            var outputs = new List<string>();
            var failures = new List<string>();
            foreach (var segment in selected)
            {
                token.ThrowIfCancellationRequested();
                try { outputs.Add(await engine.ExportSegmentAsync(editor.Source, segment, destination, token)); }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
                { failures.Add($"#{segment.Index:00} {ex.Message}"); }
            }
            ShowOutputs(outputs.ToArray());
            editor.Report($"{outputs.Count} exported · {failures.Count} failed. {string.Join(" ", failures)}".Trim());
            ActivityText.Text = $"Segments · {outputs.Count} exported · {failures.Count} failed";
        });
    }

    private Task WithSegmentEngineAsync(SegmentEditor editor, Func<RestorationEngine, CancellationToken, Task> action) =>
        WithMediaEditorAsync(editor, editor.Report, action);

    private async Task WithMediaEditorAsync(FrameworkElement editor, Action<string> report,
        Func<RestorationEngine, CancellationToken, Task> action)
    {
        if (_busy || _selectedFolder is not { } folder || LocateLegacyFile("analizar_pelis_mejorado.ps1") is not { } script) return;
        using var operation = new CancellationTokenSource();
        _healthScan = operation;
        SetAnalysisBusy(true);
        editor.IsEnabled = false;
        CancelConversionButton.Content = "Cancel task";
        CancelConversionButton.IsEnabled = true;
        CancelConversionButton.Visibility = Visibility.Visible;
        try
        {
            var settings = await MediaBridge.RunAsync<SettingsBridgeResponse>(MediaBridge.CreateRequest(
                script, "-BridgeGetSettings", folder, CurrentProfile, IncludeSubfoldersCheck.IsChecked == true));
            if (!StudioWorkspace.HasFfmpeg(settings)) throw new InvalidOperationException("Set working FFmpeg and FFprobe paths in Settings.");
            await action(new RestorationEngine(settings.FfmpegDetected, settings.FfprobeDetected), operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { report("Cancelled."); }
        catch (Exception ex) { report(ex.Message); }
        finally
        {
            _healthScan = null;
            CancelConversionButton.Visibility = Visibility.Collapsed;
            CancelConversionButton.Content = "Cancel";
            editor.IsEnabled = true;
            SetAnalysisBusy(false);
        }
    }
}
