using System.IO;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private AnalysisItem? _webSource;
    private WebExportEditor? _webEditor;
    private WebExportEditor? ActiveWebEditor => _workspaceArea == WorkspaceArea.WebExport ? EditorHost.Content as WebExportEditor : null;

    private WebExportEditor GetWebEditor(AnalysisItem source)
    {
        if (_webSource == source && _webEditor is not null) return _webEditor;
        _webSource = source;
        var editor = new WebExportEditor { SafetyMarginPercent = _preferences.EffectiveWebMargin };
        _webEditor = editor;
        editor.Changed += UpdatePrimaryAction;
        Dispatcher.BeginInvoke(async () =>
        {
            if (!ReferenceEquals(ActiveWebEditor, editor))
            {
                if (ReferenceEquals(_webEditor, editor)) _webEditor = null;
                return;
            }
            await WithMediaEditorAsync(editor, editor.Report, async (engine, token) =>
            {
                var media = await engine.InspectAsync(source.FilePath, token);
                editor.FrameRequested = (seconds, ct) => engine.ReadSplitFrameAsync(source.FilePath, seconds, ct);
                editor.SetSource(media, await engine.FindWebEncodersAsync(token));
            });
            if (!editor.HasSource && ReferenceEquals(_webEditor, editor)) _webEditor = null;
        });
        return editor;
    }

    private Task RunWebExportAsync(WebExportEditor editor, WebExportOptions options)
    {
        if (_webSource is not { } source) return Task.CompletedTask;
        var folder = Path.GetDirectoryName(source.FilePath)!;
        var destination = _preferences.ExportFolder ?? folder;
        if (!Directory.Exists(destination))
        {
            editor.Report("Output folder unavailable. Choose a folder in Settings.");
            return Task.CompletedTask;
        }
        if (UseQueue)
        {
            Enqueue([new QueueRecipe(JobKind.WebExport, source.FilePath, folder, CurrentProfile, false, Destination: destination, WebExport: options)]);
            return Task.CompletedTask;
        }
        if (_queue?.HasActive == true)
        {
            editor.Report("Wait for active jobs or select Add to queue.");
            return Task.CompletedTask;
        }
        return WithMediaEditorAsync(editor, editor.Report, async (engine, token) =>
        {
            RequireIdleQueue();
            var progress = new Progress<RestorationProgress>(update => ActivityText.Text = update.Status);
            var output = await engine.ExportWebAsync(source.FilePath, destination, options, progress, token);
            ShowOutputs(output);
            editor.Report($"Saved {Path.GetFileName(output)}");
            ActivityText.Text = $"Web export saved · {output}";
        });
    }
}
