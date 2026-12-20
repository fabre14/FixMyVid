using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private WorkflowQueue? _queue;
    private bool _renderingQueue, _closingQueue;

    private void OpenQueue()
    {
        try
        {
            var script = LocateLegacyFile("analizar_pelis_mejorado.ps1") ?? throw new InvalidOperationException("The media engine was not found.");
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FixMyVid", "queue.json");
            _queue = new WorkflowQueue(path, (recipe, progress, token) => QueuedMediaJobs.RunAsync(script, recipe, progress, token));
            _queue.Changed += () => Dispatcher.BeginInvoke(RenderQueue);
            _queue.Start();
            StartAutomation(Path.GetDirectoryName(path)!);
            RenderQueue();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or System.Text.Json.JsonException)
        {
            QueueStateText.Text = $"Queue unavailable: {ex.Message}";
            QueueControls.IsEnabled = false;
            QueueSidebarText.Text = "Queue · Unavailable";
        }
    }

    private async void CloseQueue(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (e.Cancel || _queue is not { } queue) return;
        if (!queue.HasActive) { queue.Dispose(); _queue = null; return; }
        e.Cancel = true;
        if (_closingQueue) return;
        _closingQueue = true;
        IsEnabled = false;
        await queue.StopAsync();
        queue.Dispose();
        _queue = null;
        Close();
    }

    private void RenderQueue()
    {
        if (_queue is not { } queue || _closingQueue) return;
        ShowQueue(queue.Snapshot, queue.StorageError);
    }

    internal void ShowQueue(QueueSnapshot state, string? storageError)
    {
        _renderingQueue = true;
        if (_workspaceArea == WorkspaceArea.Queue)
        {
            var selected = (QueueJobs.SelectedItem as QueueJob)?.Id;
            QueueEmpty.Visibility = state.Jobs.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            QueueJobs.Visibility = state.Jobs.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            ClearFinished.Visibility = state.Jobs.Any(job => job.State == JobState.Completed) ? Visibility.Visible : Visibility.Collapsed;
            QueueJobs.ItemsSource = state.Jobs;
            QueueJobs.SelectedItem = state.Jobs.FirstOrDefault(job => job.Id == selected);
        }
        QueuePause.Content = state.Paused ? "Resume queue" : "Pause queue";
        QueueLimit.SelectedIndex = state.Limit - 1;
        QueueStateText.Text = storageError ??
            $"{(state.Paused ? "Paused · " : "")}{state.Jobs.Count(job => job.State == JobState.Running)} running · {state.Jobs.Count(job => job.State == JobState.Pending)} waiting";
        var activeCount = state.Jobs.Count(job => job.State is JobState.Pending or JobState.Running);
        QueueBadge.Text = activeCount > 0 ? $"  {activeCount}" : "";
        QueueBadge.ToolTip = QueueStateText.Text;
        QueueSidebarText.Text = $"Queue · {QueueStateText.Text} · limit {state.Limit}";
        _renderingQueue = false;
    }

    private void ReturnToLibrary_Click(object sender, RoutedEventArgs e) => NavigateTo(WorkspaceArea.Conversion);

    private void QueueSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (QueueJobs.SelectedItem is not QueueJob job)
        {
            JobInspector.Visibility = Visibility.Collapsed;
            return;
        }
        JobInspector.Visibility = Visibility.Visible;
        JobTitle.Text = job.Name;
        JobTitle.ToolTip = job.Recipe.Source;
        JobNote.Text = job.Output ?? job.Message;
        MoveUp.Visibility = MoveDown.Visibility = job.State == JobState.Pending ? Visibility.Visible : Visibility.Collapsed;
        RetryJob.Visibility = job.State is JobState.Failed or JobState.Cancelled or JobState.Interrupted ? Visibility.Visible : Visibility.Collapsed;
        CancelJob.Visibility = job.State is JobState.Running or JobState.Pending ? Visibility.Visible : Visibility.Collapsed;
        RevealJob.Visibility = job.State == JobState.Completed && !string.IsNullOrEmpty(job.Output) ? Visibility.Visible : Visibility.Collapsed;
        RemoveJob.Visibility = job.State == JobState.Running ? Visibility.Collapsed : Visibility.Visible;
    }

    private void EditQueue(Action<WorkflowQueue> change)
    {
        if (_queue is not { } queue) { ActivityText.Text = "The persistent queue is unavailable."; return; }
        try { change(queue); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { QueueStateText.Text = ex.Message; }
    }

    private void Enqueue(IEnumerable<QueueRecipe> recipes)
    {
        if (_queue is not { } queue) { ActivityText.Text = "The persistent queue is unavailable."; return; }
        try
        {
            queue.Add(recipes);
            NavigateTo(WorkspaceArea.Queue);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { ActivityText.Text = $"Could not enqueue jobs. {ex.Message}"; }
    }

    private void QueuePause_Click(object sender, RoutedEventArgs e) => EditQueue(queue => queue.SetPaused(!queue.Snapshot.Paused));
    private void QueueLimit_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_renderingQueue && QueueLimit.SelectedIndex >= 0) EditQueue(queue => queue.SetLimit(QueueLimit.SelectedIndex + 1));
    }
    private void QueueClear_Click(object sender, RoutedEventArgs e) => EditQueue(queue => queue.ClearCompleted());
    private async void QueueJob_Click(object sender, RoutedEventArgs e)
    {
        if (QueueJobs.SelectedItem is not QueueJob job || sender is not Button { Tag: string action }) return;
        if (action == "Reveal" && job.Output is { } output) { RevealOutput(output); return; }
        if (action == "Remove" && job.WatchReceipt is not null && job.State is not (JobState.Running or JobState.Completed))
        {
            var choice = await ChooseInlineAsync("Remove watched job", job.Name +
                " will be detected again if its rule is active. You can also skip this revision for this rule.",
                "Detect again", "Skip this revision");
            if (choice != MessageBoxResult.Cancel)
                EditQueue(queue => queue.Remove(job.Id, rediscover: choice == MessageBoxResult.Yes));
            return;
        }
        EditQueue(queue =>
        {
            switch (action)
            {
                case "Up": queue.Move(job.Id, -1); break;
                case "Down": queue.Move(job.Id, 1); break;
                case "Retry": queue.Retry(job.Id); break;
                case "Cancel": queue.Cancel(job.Id); break;
                case "Remove": queue.Remove(job.Id); break;
            }
        });
    }
}
