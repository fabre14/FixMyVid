using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FixMyVid.Next;

internal enum JobState { Pending, Running, Completed, Failed, Cancelled, Interrupted }
internal enum JobKind { Restoration, Loudness, Conversion, Segment, WebExport }

internal sealed record QueueRecipe(JobKind Kind, string Source, string Folder, string Profile, bool IncludeSubfolders,
    RestorationRequest? Restoration = null, int? AudioTrack = null, string? Conversion = null, string Quality = "18",
    double? EstimatedSeconds = null, string? Destination = null, WorkflowPreset? Preset = null, MediaSegment? Segment = null, WebExportOptions? WebExport = null)
{
    public string OutputFolder => Destination ?? Path.GetDirectoryName(Source) ?? Folder;
}

internal sealed record QueueJob(Guid Id, QueueRecipe Recipe, JobState State = JobState.Pending, string Message = "Waiting",
    double? Percent = null, double? EtaSeconds = null, string? Output = null, string? SourceStamp = null,
    string? WatchReceipt = null)
{
    public string Name => Recipe.Segment?.FileName(Recipe.Source) ?? Path.GetFileName(Recipe.Source);
    public string Operation => Recipe.Restoration?.Mode.ToString() ?? Recipe.Conversion ?? Recipe.Kind.ToString();
    public string Progress => Percent is { } percent ? $"{percent:0}%" : "—";
    public string Estimate => State is JobState.Pending or JobState.Running &&
        (EtaSeconds ?? Recipe.EstimatedSeconds) is double seconds && seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds
        ? StudioWorkspace.Duration(TimeSpan.FromSeconds(seconds)) : "—";
}

internal sealed record QueueSnapshot(int Version, bool Paused, int Limit, QueueJob[] Jobs, string[]? WatchReceipts = null);

internal sealed class WorkflowQueue : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly object _gate = new();
    private readonly string _path;
    private readonly FileStream _lease;
    private readonly Func<QueueRecipe, IProgress<RestorationProgress>, CancellationToken, Task<string>> _execute;
    private readonly Dictionary<Guid, (Task Task, CancellationTokenSource Cancellation)> _active = [];
    private QueueSnapshot _snapshot;
    private bool _started, _stopping, _foreground;
    public event Action? Changed;
    public string? StorageError { get; private set; }
    public QueueSnapshot Snapshot { get { lock (_gate) return _snapshot with { Jobs = [.. _snapshot.Jobs] }; } }
    public bool HasActive { get { lock (_gate) return _active.Count > 0; } }

    public WorkflowQueue(string path, Func<QueueRecipe, IProgress<RestorationProgress>, CancellationToken, Task<string>> execute)
    {
        _path = path;
        _execute = execute;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            _snapshot = File.Exists(path)
                ? JsonSerializer.Deserialize<QueueSnapshot>(File.ReadAllText(path), Json) ?? throw new InvalidDataException("Empty queue data.")
                : new(1, false, 1, []);
            if (_snapshot.Version != 1 || _snapshot.Limit is < 1 or > 4 || _snapshot.Jobs is null)
                throw new InvalidDataException("Unsupported queue data.");
            if (_snapshot.Jobs.Any(job => job?.Recipe is null || string.IsNullOrWhiteSpace(job.Recipe.Source)) ||
                _snapshot.Jobs.Select(job => job.Id).Distinct().Count() != _snapshot.Jobs.Length)
                throw new InvalidDataException("Invalid queue jobs.");
            // Recover the receipt of a watched job created before receipts included rule IDs.
            if (_snapshot.WatchReceipts is { Length: > 0 } receipts)
            {
                var legacy = receipts.ToHashSet(StringComparer.Ordinal);
                _snapshot = _snapshot with { Jobs = _snapshot.Jobs.Select(job =>
                    job is { WatchReceipt: null, SourceStamp: { } stamp, Recipe: { Preset: not null, Destination: not null, Segment: null } }
                    && legacy.Contains(stamp) ? job with { WatchReceipt = stamp } : job).ToArray() };
            }
            if (_snapshot.Jobs.Any(job => job.State == JobState.Running))
                Save(_snapshot with { Jobs = _snapshot.Jobs.Select(job => job.State == JobState.Running
                    ? job with { State = JobState.Interrupted, Message = "Interrupted. Retry after checking the output.", EtaSeconds = null }
                    : job).ToArray() });
        }
        catch { _lease.Dispose(); throw; }
    }

    private void Save(QueueSnapshot state)
    {
        var partial = _path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, state, Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(partial, _path, overwrite: true);
            _snapshot = state;
            StorageError = null;
        }
        finally { MediaBridge.TryDelete(partial); }
    }

    private void Change(Func<QueueSnapshot, QueueSnapshot> change)
    {
        lock (_gate)
        {
            if (_stopping) return;
            var next = change(_snapshot);
            if (ReferenceEquals(next, _snapshot)) return;
            Save(next);
            Pump();
            Changed?.Invoke();
        }
    }

    public void Start() { lock (_gate) { _started = true; Pump(); Changed?.Invoke(); } }
    public bool TryReserveForeground()
    {
        lock (_gate)
        {
            if (_stopping || _foreground || _active.Count != 0) return false;
            _foreground = true;
            return true;
        }
    }

    public void ForegroundBusy(bool busy) { lock (_gate) { _foreground = busy; Pump(); } }
    public void Add(IEnumerable<QueueRecipe> recipes) =>
        Change(state => state with { Jobs = [.. state.Jobs, .. recipes.Select(recipe =>
            new QueueJob(Guid.NewGuid(), recipe, SourceStamp: AutomationStore.SourceStamp(new FileInfo(recipe.Source))))] });
    public void AddWatched(IEnumerable<(string Stamp, string Receipt, QueueRecipe Recipe)> candidates, CancellationToken token) => Change(state =>
    {
        token.ThrowIfCancellationRequested();
        var known = new HashSet<string>(state.WatchReceipts ?? [], StringComparer.Ordinal);
        var additions = new List<QueueJob>();
        foreach (var (stamp, receipt, recipe) in candidates)
        {
            // Legacy receipts had no rule identity. Respect them to avoid replaying a library on upgrade.
            if (known.Contains(stamp) || !known.Add(receipt)) continue;
            additions.Add(new(Guid.NewGuid(), recipe, SourceStamp: stamp, WatchReceipt: receipt));
        }
        token.ThrowIfCancellationRequested();
        return additions.Count == 0 ? state : state with { Jobs = [.. state.Jobs, .. additions], WatchReceipts = [.. known] };
    });
    public void SetPaused(bool paused) => Change(state => state with { Paused = paused });
    public void SetLimit(int limit) => Change(state => state with { Limit = Math.Clamp(limit, 1, 4) });
    public void ClearCompleted() => Change(state => state with { Jobs = state.Jobs.Where(job => job.State != JobState.Completed).ToArray() });
    public void Remove(Guid id, bool rediscover = true) => Change(state =>
    {
        var job = state.Jobs.FirstOrDefault(item => item.Id == id);
        if (job is null || job.State == JobState.Running) return state;
        var receipts = state.WatchReceipts;
        if (rediscover && job.State != JobState.Completed && job.WatchReceipt is { } receipt)
            receipts = receipts?.Where(key => key != receipt).ToArray();
        return state with { Jobs = state.Jobs.Where(item => item.Id != id).ToArray(), WatchReceipts = receipts };
    });
    public void Retry(Guid id) => Update(id, job => job.State is JobState.Failed or JobState.Cancelled or JobState.Interrupted
        ? job with { State = JobState.Pending, Message = "Waiting", Percent = null, EtaSeconds = null, Output = null } : job);
    public void Cancel(Guid id)
    {
        lock (_gate)
        {
            if (_active.TryGetValue(id, out var running)) _ = running.Cancellation.CancelAsync();
            else Update(id, job => job.State == JobState.Pending ? job with { State = JobState.Cancelled, Message = "Cancelled" } : job);
        }
    }

    public void Move(Guid id, int direction) => Change(state =>
    {
        var jobs = state.Jobs.ToArray();
        var index = Array.FindIndex(jobs, job => job.Id == id && job.State == JobState.Pending);
        if (index < 0 || direction is not (-1 or 1)) return state;
        for (var next = index + direction; next >= 0 && next < jobs.Length; next += direction)
            if (jobs[next].State == JobState.Pending)
            {
                (jobs[next], jobs[index]) = (jobs[index], jobs[next]);
                return state with { Jobs = jobs };
            }
        return state;
    });

    private void Update(Guid id, Func<QueueJob, QueueJob> update) =>
        Change(state => WithJob(state, id, update));

    private static QueueSnapshot WithJob(QueueSnapshot state, Guid id, Func<QueueJob, QueueJob> update) =>
        state with { Jobs = state.Jobs.Select(job => job.Id == id ? update(job) : job).ToArray() };

    private void Pump()
    {
        if (!_started || _stopping || _foreground || _snapshot.Paused || StorageError is not null) return;
        while (_active.Count < _snapshot.Limit)
        {
            // Serialize jobs sharing an output folder to protect legacy output name allocation.
            var job = _snapshot.Jobs.FirstOrDefault(job => job.State == JobState.Pending &&
                !_snapshot.Jobs.Any(other => _active.ContainsKey(other.Id) &&
                    StringComparer.OrdinalIgnoreCase.Equals(other.Recipe.OutputFolder, job.Recipe.OutputFolder)));
            if (job is null) return;
            if (!TrySave(WithJob(_snapshot, job.Id, item => item with { State = JobState.Running, Message = "Starting" }))) return;
            var cancellation = new CancellationTokenSource();
            _active.Add(job.Id, (Task.Run(() => ExecuteAsync(job, cancellation.Token)), cancellation));
        }
    }

    private bool TrySave(QueueSnapshot state)
    {
        try { Save(state); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StorageError = $"Queue storage error: {ex.Message}";
            return false;
        }
    }

    private async Task ExecuteAsync(QueueJob job, CancellationToken token)
    {
        var started = DateTime.UtcNow;
        var checkpoint = DateTime.MinValue;
        var progress = new QueueProgress(value =>
        {
            lock (_gate)
            {
                var now = DateTime.UtcNow;
                if (StorageError is not null || now - checkpoint < TimeSpan.FromSeconds(2)) return;
                checkpoint = now;
                double? eta = value.Percent is > 0 and < 100
                    ? Math.Min(864000, (now - started).TotalSeconds * (100 / value.Percent.Value - 1)) : null;
                TrySave(WithJob(_snapshot, job.Id, item => item with { Message = value.Status, Percent = value.Percent, EtaSeconds = eta }));
                Changed?.Invoke();
            }
        });
        JobState state;
        string message;
        string? output = null;
        try
        {
            token.ThrowIfCancellationRequested();
            // Keep the same file readable but deny writers and replacements throughout processing.
            using var source = new FileStream(job.Recipe.Source, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (job.SourceStamp is null || job.SourceStamp != AutomationStore.SourceStamp(new FileInfo(job.Recipe.Source)))
                throw new InvalidOperationException("Source changed or unverified. Rescan and add a new job.");
            output = await _execute(job.Recipe, progress, token);
            state = JobState.Completed;
            message = "Completed";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { state = JobState.Cancelled; message = "Cancelled"; }
        catch (Exception ex) { state = JobState.Failed; message = ex.Message; }
        lock (_gate)
        {
            if (_stopping && state == JobState.Cancelled) { state = JobState.Interrupted; message = "Interrupted on close"; }
            if (_active.Remove(job.Id, out var running)) running.Cancellation.Dispose();
            var finished = WithJob(_snapshot, job.Id, item => item with
            { State = state, Message = message, Output = output, Percent = state == JobState.Completed ? 100 : null, EtaSeconds = null });
            if (!TrySave(finished)) _snapshot = finished;
            Pump();
            Changed?.Invoke();
        }
    }

    public async Task StopAsync()
    {
        (Task Task, CancellationTokenSource Cancellation)[] active;
        lock (_gate)
        {
            _stopping = true;
            active = _active.Values.ToArray();
            foreach (var job in active) _ = job.Cancellation.CancelAsync();
        }
        await Task.WhenAll(active.Select(job => job.Task));
    }

    public void Dispose() { lock (_gate) { _stopping = true; _lease.Dispose(); } }

    private sealed class QueueProgress(Action<RestorationProgress> report) : IProgress<RestorationProgress>
    {
        public void Report(RestorationProgress value) => report(value);
    }
}
