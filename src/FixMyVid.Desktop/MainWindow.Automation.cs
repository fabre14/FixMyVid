using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private AutomationStore? _automationStore;
    private AutomationCatalog _automation = new(1, [], []);
    private WatchScanner _scanner = new();
    private CancellationTokenSource? _watchScan;
    private readonly DispatcherTimer _watchTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    private void StartAutomation(string directory)
    {
        _automationStore = new AutomationStore(Path.Combine(directory, "workflows.json"));
        try { _automation = _automationStore.Load(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
        {
            _automationStore = null;
            ActivityText.Text = $"Workflow settings could not be loaded: {ex.Message}";
            return;
        }
        _watchTimer.Tick += WatchTick;
        _watchTimer.Start();
        Closed += (_, _) => { _watchTimer.Stop(); _watchScan?.Cancel(); };
    }

    private async void WatchTick(object? sender, EventArgs e)
    {
        if (_watchScan is not null || _closingQueue || _queue is not { } queue || !_automation.Rules.Any(rule => rule.Enabled)) return;
        using var cancellation = new CancellationTokenSource();
        _watchScan = cancellation;
        var catalog = _automation;
        var scanner = _scanner;
        try { await Task.Run(() => scanner.Scan(catalog, queue, DateTime.UtcNow, cancellation.Token)); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        { ActivityText.Text = $"Watch folders: {ex.Message}"; }
        finally { _watchScan = null; }
    }

    private void Workflow_Click(object sender, RoutedEventArgs e) => OpenWorkflow(GetActionSelection(), null, null);

    private async void OpenWorkflow(List<AnalysisItem> selection, Func<WorkflowPreset?>? capture, JobKind? kind)
    {
        if (_busy || HasInlineTool) return;
        if (_automationStore is not { } store || _queue is not { } queue)
        {
            ActivityText.Text = "Workflow settings are unavailable.";
            return;
        }
        Func<WorkflowPreset, bool>? apply = _selectedFolder is { } folder && selection.Count > 0
            ? preset =>
            {
                if (kind.HasValue && preset.Kind != kind.Value)
                    throw new InvalidOperationException("Choose a preset for this tool.");
                var targets = selection;
                if (preset.Kind == JobKind.Conversion)
                {
                    if (!ConversionScope.FromFiles(selection).Offers(preset.Conversion))
                        throw new InvalidOperationException("This conversion preset is unavailable for the selected files.");
                    targets = ConversionWorkspace.GetTargets(selection, preset.Conversion);
                }
                if (targets.Count == 0) throw new InvalidOperationException("There are no compatible files in the selection.");
                queue.Add(targets.Select(item => AutomationStore.Apply(preset, item.FilePath,
                    preset.Kind == JobKind.Conversion ? folder : Path.GetDirectoryName(item.FilePath)!,
                    IncludeSubfoldersCheck.IsChecked == true)));
                return true;
            } : null;
        var dialog = new WorkflowPanel(_automation, catalog =>
        {
            store.Save(catalog);
            _watchScan?.Cancel();
            _scanner = new WatchScanner();
            _automation = catalog;
        }, capture, apply);
        if (await ShowInlineToolAsync(dialog) && dialog.Applied) NavigateTo(WorkspaceArea.Queue);
    }
}
