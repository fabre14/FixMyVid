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
            gates[recipe.Source] = gate;
            starts.Enqueue(recipe.Source);
            return await gate.Task.WaitAsync(token);
        }
        static async Task Wait(Func<bool> ready)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!ready()) await Task.Delay(20, timeout.Token);
        }
        QueueRecipe Job(string name) => new(JobKind.Conversion, name, Path.Combine(folder, name), "profile", false,
            Conversion: "VIDEO", EstimatedSeconds: 30);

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
            queue.SetLimit(2);
            await Wait(() => starts.Count == 2);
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
        Check(jobs.All(job => job.State == JobState.Completed) && File.Exists(jobs[1].Output) &&
            Directory.EnumerateFiles(folder, "*_fixed*.mkv").Any(),
            "The persistent queue executes real conversion and restoration jobs through the application engines");
        await real.StopAsync();
    }
}
