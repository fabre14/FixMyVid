using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private enum RestoreSetup { Restoration, Crop, Loudness }

    private AnalysisItem? _setupItem;
    private readonly Dictionary<RestoreSetup, FrameworkElement> _restoreSetups = [];
    private CancellationTokenSource? _sourceInspection;
    private RestoreSetup? _inspectingMode;

    private FrameworkElement RestorationSetup(List<AnalysisItem> selection, RestoreSetup mode)
    {
        var item = selection.Count == 1 ? selection[0] : null;
        if (_setupItem != item)
        {
            _sourceInspection?.Cancel();
            _restoreSetups.Clear();
            _setupItem = item;
        }
        if (_inspectingMode != mode) _sourceInspection?.Cancel();
        if (item is null) return SetupMessage("Select one video to configure this tool.");
        if (_restoreSetups.TryGetValue(mode, out var existing)) return existing;
        var message = SetupMessage("Reading video and audio tracks…");
        _restoreSetups[mode] = message;
        _ = LoadRestorationSetupAsync(item, mode, message);
        return message;
    }

    private static TextBlock SetupMessage(string message) => new()
    {
        Text = message, Margin = new Thickness(14, 14, 14, 0), TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Top
    };

    private async Task LoadRestorationSetupAsync(AnalysisItem item, RestoreSetup mode, TextBlock message)
    {
        using var inspection = new CancellationTokenSource();
        _sourceInspection = inspection;
        _inspectingMode = mode;
        try
        {
            var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
            if (script is null || _selectedFolder is not { } folder)
                throw new InvalidOperationException("Open a folder with the media tools installed.");
            var include = IncludeSubfoldersCheck.IsChecked == true;
            var loudnessOnly = mode == RestoreSetup.Loudness;
            var (engine, media) = await RestorationWorkspace.InspectSourceAsync(script, folder, CurrentProfile, include,
                item, !loudnessOnly, new Progress<string>(status => message.Text = status), inspection.Token);
            inspection.Token.ThrowIfCancellationRequested();
            var kind = loudnessOnly ? JobKind.Loudness : JobKind.Restoration;
            var editor = new RestorationEditor(item.FilePath, engine, media, mode == RestoreSetup.Crop, loudnessOnly)
            {
                ActivityReported = status => ActivityText.Text = status,
                TryReserveForeground = () => _queue?.TryReserveForeground() != false,
                ForegroundChanged = busy => SetRestorationBusy(busy),
                QueueRequested = (request, track) => Enqueue([new QueueRecipe(kind, item.FilePath, Path.GetDirectoryName(item.FilePath)!,
                    CurrentProfile, include, Restoration: request, AudioTrack: track)])
            };
            editor.ActionStateChanged += () =>
            {
                editor.ShowHardwareAdvice(_hardware);
                UpdatePrimaryAction();
            };
            editor.ShowHardwareAdvice(_hardware);
            if (_automationStore is not null)
            {
                editor.WorkflowRequested = capture => OpenWorkflow([item], capture, kind);
                editor.EnablePresets();
            }
            _restoreSetups[mode] = editor;
            UpdateQuickActions();
        }
        catch (OperationCanceledException) when (inspection.IsCancellationRequested)
        {
            if (_restoreSetups.TryGetValue(mode, out var cached) && ReferenceEquals(cached, message))
            {
                _restoreSetups.Remove(mode);
                if (ReferenceEquals(EditorHost.Content, message) || ReferenceEquals(_specializedSetup.Content, message))
                    UpdateQuickActions();
            }
        }
        catch (Exception ex) { message.Text = $"Could not read the selected video. {ex.Message}"; }
        finally { if (ReferenceEquals(_sourceInspection, inspection)) _sourceInspection = null; }
    }

    private void SetRestorationBusy(bool busy)
    {
        SetAnalysisBusy(busy);
        CancelConversionButton.Content = busy ? "Cancel task" : "Cancel";
        CancelConversionButton.IsEnabled = busy;
        CancelConversionButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (!busy) ToolWorker.Text = StudioWorkspace.Workers();
    }
}
