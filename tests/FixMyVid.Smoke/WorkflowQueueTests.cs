using System.Collections.Concurrent;
using System.IO;
using FixMyVid.Next;

internal static partial class Program
{
    private static async Task QueueWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "queue")).FullName;
        var path = Path.Combine(folder, "queue.json");
        var crashed = Path.Combine(folder, "crashed.json");
        var starts = new ConcurrentQueue<string>();
        var gates = new ConcurrentDictionary<string, TaskCompletionSource<string>>();
        async Task<string> Execute(QueueRecipe recipe, IProgress<RestorationProgress> progress, CancellationToken token)
        {
            var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            gates[Path.GetFileName(recipe.Source)] = gate;
            progress.Report(new("Fixture running", 25));
            starts.Enqueue(Path.GetFileName(recipe.Source));
            return await gate.Task.WaitAsync(token);
        }
        static async Task Wait(Func<bool> ready)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!ready()) await Task.Delay(20, timeout.Token);
        }
        QueueRecipe Job(string name)
        {
            var directory = Directory.CreateDirectory(Path.Combine(folder, name)).FullName;
            var file = Path.Combine(directory, name);
            File.WriteAllText(file, name);
            return new(JobKind.Conversion, file, directory, "profile", false, Conversion: "VIDEO", EstimatedSeconds: 30);
        }

        using (var queue = new WorkflowQueue(path, Execute))
        {
            queue.SetPaused(true);
            queue.Add([Job("a"), Job("b"), Job("c")]);
            queue.Move(queue.Snapshot.Jobs[1].Id, -1);
            queue.Start();
            Check(starts.IsEmpty && queue.Snapshot.Jobs[0].Name == "b", "Paused queue persists the reordered pending jobs");
        }
        using (var queue = new WorkflowQueue(path, Execute))
        {
            Check(queue.Snapshot is { Paused: true, Limit: 1 } && queue.Snapshot.Jobs[0].Recipe.EstimatedSeconds == 30,
                "Queue reloads pause, ordering, concurrency and job parameters");
            queue.Start();
            queue.SetPaused(false);
            await Wait(() => starts.Count == 1);
            Check(starts.Single() == "b" && queue.Snapshot.Jobs.Count(job => job.State == JobState.Running) == 1,
                "The default limit runs exactly one job in priority order");
            Check(queue.Snapshot.Jobs[0].Percent == 25 && WorkflowJson.Read<QueueSnapshot>(path).Jobs[0].Percent is null,
                "Live progress is visible without a full checkpoint for each notification");
            Check(!queue.TryReserveForeground(), "An active job blocks an immediate foreground reservation");
            queue.SetLimit(2);
            await Wait(() => starts.Count == 2);
            Check(WorkflowJson.Read<QueueSnapshot>(path).Jobs[0].Percent == 25,
                "A queue state change still flushes the latest progress immediately");
            Check(queue.Snapshot.Jobs.Count(job => job.State == JobState.Running) == 2 &&
                  queue.Snapshot.Jobs.Count(job => job.State == JobState.Pending) == 1,
                "Increasing the limit admits only the configured number of jobs");
            queue.SetPaused(true);
            gates["b"].SetException(new InvalidOperationException("fixture failure"));
            await Wait(() => queue.Snapshot.Jobs[0].State == JobState.Failed);
            queue.Retry(queue.Snapshot.Jobs[0].Id);
            queue.Cancel(queue.Snapshot.Jobs[2].Id);
            File.Copy(path, crashed);
            Check(queue.Snapshot.Jobs[0].State == JobState.Pending && queue.Snapshot.Jobs[2].State == JobState.Cancelled && starts.Count == 2,
                "Retry and cancel persist without dispatch while paused");
            await queue.StopAsync();
            Check(queue.Snapshot.Jobs[1].State == JobState.Interrupted, "Graceful shutdown records the interrupted active job");
        }
        using (var queue = new WorkflowQueue(crashed, Execute))
        {
            Check(queue.Snapshot.Jobs[1].State == JobState.Interrupted && queue.Snapshot.Jobs[2].State == JobState.Cancelled,
                "Reopening an unclean snapshot recovers running work without silently re-running it");
            queue.Retry(queue.Snapshot.Jobs[2].Id);
            queue.SetLimit(1);
            queue.Start();
            queue.SetPaused(false);
            await Wait(() => starts.Count == 3);
            gates["b"].SetResult("output.mkv");
            await Wait(() => starts.Count == 4);
            Check(queue.Snapshot.Jobs[0] is { State: JobState.Completed, Output: "output.mkv" } && starts.Last() == "c",
                "Retried work records its output and retries are available for cancelled jobs");
            queue.ClearCompleted();
            Check(queue.Snapshot.Jobs.Length == 2 && queue.Snapshot.Limit == 1, "Clearing history removes completed jobs only");
            await queue.StopAsync();
        }

        var changed = Job("replacement");
        var estimated = new QueueJob(Guid.NewGuid(), changed, EtaSeconds: 27 * 3600);
        Check(estimated.Estimate == "27:00:00" && (estimated with { EtaSeconds = 86400 }).Estimate == "24:00:00" &&
            (estimated with { State = JobState.Completed }).Estimate == "—", "Queue shows total hours and hides elapsed estimates");
        var stalePath = Path.Combine(folder, "stale.json");
        using (var paused = new WorkflowQueue(stalePath, Execute))
        {
            paused.SetPaused(true);
            Check(paused.TryReserveForeground(), "Idle queue grants an exclusive foreground reservation");
            paused.Start();
            paused.Add([changed]);
            paused.SetPaused(false);
            Check(!paused.HasActive && paused.Snapshot.Jobs.Single().State == JobState.Pending,
                "Pending dispatch waits for the foreground operation even when the queue resumes");
            paused.SetPaused(true);
            paused.ForegroundBusy(false);
        }
        File.WriteAllText(changed.Source, "a different file");
        using (var reopened = new WorkflowQueue(stalePath, Execute))
        {
            reopened.Start();
            reopened.SetPaused(false);
            await Wait(() => reopened.Snapshot.Jobs.Single().State == JobState.Failed);
            var stale = reopened.Snapshot.Jobs.Single();
            reopened.Retry(stale.Id);
            await Wait(() => reopened.Snapshot.Jobs.Single().State == JobState.Failed);
            Check(stale.Message.Contains("Source changed") && !starts.Contains("replacement"),
                "A replaced source never reaches the executor, even after queue restart and retry");
        }
        var locked = Job("locked");
        using (var guard = new WorkflowQueue(Path.Combine(folder, "guard.json"), Execute))
        {
            guard.Add([locked]);
            guard.Start();
            await Wait(() => starts.Contains("locked"));
            try
            {
                using var writer = File.Open(locked.Source, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                Check(false, "An active source must reject writers");
            }
            catch (IOException) { Check(true, "A source cannot be modified during queue execution"); }
            await guard.StopAsync();
            using var unlocked = File.Open(locked.Source, FileMode.Open, FileAccess.Write, FileShare.None);
            Check(unlocked.CanWrite, "Stopping the queue releases the source file");
        }
        using (var parallel = new WorkflowQueue(Path.Combine(folder, "destinations.json"), Execute))
        {
            parallel.SetLimit(2);
            parallel.Add([Job("one") with { Destination = folder }, Job("two") with { Destination = folder + "\\" }, Job("three")]);
            parallel.Start();
            await Wait(() => starts.Contains("one") && starts.Contains("three"));
            Check(!starts.Contains("two"), "A trailing separator cannot bypass destination serialization");
            gates["one"].SetResult("first.mkv");
            await Wait(() => starts.Contains("two"));
            Check(parallel.Snapshot.Jobs[1].State == JobState.Running, "Releasing a destination dispatches the next waiting job");
            await parallel.StopAsync();
        }
        var staging = Directory.CreateDirectory(Path.Combine(folder, "staging"));
        var temporary = Path.Combine(staging.FullName, "temporary.log");
        using (File.Create(temporary)) MediaBridge.TryCleanStaging(staging);
        MediaBridge.TryCleanStaging(staging);
        Check(!Directory.Exists(staging.FullName), "Temporary cleanup tolerates a locked file and can be retried");
        var source = Path.Combine(folder, "source.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=160x90:r=24:d=1", "-c:v", "libx264", source);
        using var real = new WorkflowQueue(Path.Combine(folder, "real.json"),
            (recipe, progress, token) => QueuedMediaJobs.RunAsync(script, recipe, progress, token));
        real.Add([new(JobKind.Conversion, source, folder, "samsung_tizen_qled", false, Conversion: "REMUX_CONTAINER"),
            new(JobKind.Restoration, source, folder, "samsung_tizen_qled", false,
                Restoration: new(source, RestorationMode.Lanczos, 720, 0, null))]);
        real.Start();
        await Wait(() => real.Snapshot.Jobs.All(job => job.State is JobState.Completed or JobState.Failed));
        var jobs = real.Snapshot.Jobs;
        Check(jobs.All(job => job.State == JobState.Completed && File.Exists(job.Output)) &&
            Directory.EnumerateFiles(folder, "*_fixed*.mkv").Any(),
            "The persistent queue executes real conversion and restoration jobs through the application engines");
        await real.StopAsync();
    }
}
