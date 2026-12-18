using System.IO;
using FixMyVid.Next;

internal static partial class Program
{
    private static async Task AutomationWorkflow()
    {
        var root = Directory.CreateDirectory(Path.Combine(work, "automation")).FullName;
        var input = Directory.CreateDirectory(Path.Combine(root, "in")).FullName;
        var output = Directory.CreateDirectory(Path.Combine(root, "out")).FullName;
        var source = Path.Combine(input, "source.mkv");
        var export = Path.Combine(root, "preset.json");
        var store = new AutomationStore(Path.Combine(root, "workflows.json"));
        var preset = new WorkflowPreset(Guid.NewGuid(), "Lanczos SDR", "Fast resize", JobKind.Restoration,
            new RestorationOptions(KeepHdr: false, PreCleanup: PreCleanupMode.Noise, TargetHeight: 720));
        var remux = new WorkflowPreset(Guid.NewGuid(), "Remux", "", JobKind.Conversion, Conversion: "REMUX_CONTAINER");
        var rule = new WatchRule(Guid.NewGuid(), input, output, "mkv", remux.Id);
        var catalog = new AutomationCatalog(1, [preset, remux], [rule]);
        store.Save(catalog);
        AutomationStore.Export(export, preset);
        var imported = AutomationStore.Import(export);
        Check(store.Load().Presets.SequenceEqual([preset, remux]) && store.Load().Rules.Single() == rule &&
            imported.Id != preset.Id && (imported with { Id = preset.Id }) == preset &&
            !File.ReadAllText(export).Contains(input), "Presets and paused watch rules round-trip, and exports contain no source paths");
        var rejected = false;
        try { AutomationStore.Validate(preset with { Options = preset.Options! with { KeepHdr = true } }); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "An imported preset cannot combine Keep HDR10 with SDR pre-cleanup");

        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=160x90:r=24:d=1", "-c:v", "libx264", source);
        await File.WriteAllTextAsync(Path.Combine(input, "exclude.txt"), "not a video");
        var now = DateTime.UtcNow.AddSeconds(20);
        var path = Path.Combine(root, "queue.json");
        using (var queue = new WorkflowQueue(path, (recipe, progress, token) => QueuedMediaJobs.RunAsync(script, recipe, progress, token)))
        {
            queue.SetPaused(true);
            queue.Start();
            var watcher = new WatchScanner();
            watcher.Scan(catalog, queue, now);
            Check(queue.Snapshot.Jobs.Length == 0, "Watch rules are disabled by default");
            catalog = catalog with { Rules = [rule with { Enabled = true }] };
            watcher.Scan(catalog, queue, now);
            using (var writing = File.Open(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                watcher.Scan(catalog, queue, now.AddSeconds(11));
                Check(queue.Snapshot.Jobs.Length == 0, "Watch waits for an exclusive read of a stable file");
            }
            watcher.Scan(catalog, queue, now.AddSeconds(12));
            watcher.Scan(catalog, queue, now.AddSeconds(23));
            Check(queue.Snapshot.Jobs is [{ State: JobState.Pending }] && queue.Snapshot.Jobs[0].Recipe.Destination == output,
                "A stable watch file is enqueued once with its configured output while the queue is paused");
            queue.Add([AutomationStore.Apply(imported, source, input, false, output)]);
            queue.SetPaused(false);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (queue.Snapshot.Jobs.Any(job => job.State is JobState.Pending or JobState.Running))
                await Task.Delay(25, timeout.Token);
            var jobs = queue.Snapshot.Jobs;
            Check(jobs.All(job => job.State == JobState.Completed) && Directory.GetFiles(output, "*.mkv").Length == 2 &&
                Directory.GetFiles(input, "*.mkv").Length == 1, "Watch conversion and applied restoration write to the configured output folder");
            queue.ClearCompleted();
            await queue.StopAsync();
        }
        using var reopened = new WorkflowQueue(path, (_, _, _) => throw new InvalidOperationException());
        var scanner = new WatchScanner();
        scanner.Scan(catalog, reopened, now.AddSeconds(30));
        scanner.Scan(catalog, reopened, now.AddSeconds(45));
        Check(reopened.Snapshot.Jobs.Length == 0, "Watch receipts suppress duplicates after restart and clearing completed jobs");
        reopened.SetPaused(true);
        var second = rule with { Id = Guid.NewGuid(), Output = Directory.CreateDirectory(Path.Combine(root, "second")).FullName, Enabled = true };
        catalog = catalog with { Rules = [catalog.Rules.Single(), second] };
        store.Save(catalog);
        scanner.Scan(catalog, reopened, now.AddMinutes(1));
        scanner.Scan(catalog, reopened, now.AddMinutes(2));
        Check(reopened.Snapshot.Jobs.Single().Recipe.Destination == second.Output, "A second rule can process the same revision in a new destination");
        reopened.Remove(reopened.Snapshot.Jobs.Single().Id);
        scanner.Scan(catalog, reopened, now.AddMinutes(3));
        Check(reopened.Snapshot.Jobs.Single().Recipe.Destination == second.Output, "Removing a pending job releases only its watch receipt");
        reopened.Remove(reopened.Snapshot.Jobs.Single().Id, rediscover: false);
        scanner.Scan(catalog, reopened, now.AddMinutes(4));
        Check(reopened.Snapshot.Jobs.Length == 0, "An explicit skip suppresses this revision");
        File.SetLastWriteTimeUtc(source, File.GetLastWriteTimeUtc(source).AddSeconds(-30));
        scanner.Scan(catalog, reopened, now.AddMinutes(5));
        scanner.Scan(catalog, reopened, now.AddMinutes(6));
        scanner.Scan(catalog, reopened, now.AddMinutes(7));
        Check(reopened.Snapshot.Jobs.Length == 2 && reopened.Snapshot.Jobs.Select(job => job.Recipe.Destination).Distinct().Count() == 2,
            "Each rule receives a changed revision once, even while the queue is paused");
    }
}
