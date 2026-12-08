using System.IO;
using System.Windows;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private AnalysisItem? _segmentSource;
    private SegmentEditor? _segmentEditor;
    private SegmentEditor? ActiveSegments => _workspaceArea == WorkspaceArea.Conversion ? _specializedSetup.Content as SegmentEditor : null;

    private SegmentEditor GetSegmentEditor(AnalysisItem source)
    {
        if (_segmentSource == source && _segmentEditor is not null) return _segmentEditor;
        _segmentSource = source;
        var editor = new SegmentEditor(source.FilePath, _automation.Presets);
        _segmentEditor = editor;
        editor.Changed += UpdatePrimaryAction;
        editor.AnalyzeRequested = async () => await AnalyzeSegmentsAsync(editor);
        editor.Report("Waiting to analyze the selected video…");
        Dispatcher.BeginInvoke(async () =>
        {
            if (ReferenceEquals(ActiveSegments, editor)) await AnalyzeSegmentsAsync(editor);
        });
        return editor;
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
        var selected = editor.Selection;
        var folder = Path.GetDirectoryName(editor.Source)!;
        if (UseQueue || editor.SelectedPreset is not null)
        {
            Enqueue(selected.Select(segment => new QueueRecipe(JobKind.Segment, editor.Source, folder, CurrentProfile, false,
                Preset: editor.SelectedPreset, Segment: segment)));
            return Task.CompletedTask;
        }
        return WithSegmentEngineAsync(editor, async (engine, token) =>
        {
            var completed = 0;
            var failures = new List<string>();
            foreach (var segment in selected)
            {
                token.ThrowIfCancellationRequested();
                try { await engine.ExportSegmentAsync(editor.Source, segment, folder, token); completed++; }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
                { failures.Add($"#{segment.Index:00} {ex.Message}"); }
            }
            editor.Report($"{completed} exported · {failures.Count} failed. {string.Join(" ", failures)}".Trim());
            ActivityText.Text = $"Segments · {completed} exported · {failures.Count} failed";
        });
    }

    private async Task WithSegmentEngineAsync(SegmentEditor editor, Func<RestorationEngine, CancellationToken, Task> action)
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
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { editor.Report("Cancelled."); }
        catch (Exception ex) { editor.Report(ex.Message); }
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
