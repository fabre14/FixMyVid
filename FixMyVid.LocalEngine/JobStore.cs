using System.Collections.Concurrent;

namespace FixMyVid.LocalEngine;

public sealed class JobStore
{
    private readonly ConcurrentDictionary<string, EngineJob> _jobs = new(StringComparer.Ordinal);

    public EngineJob CreateAnalysisJob() => CreateJob("analyze");
    public EngineJob CreateConversionJob() => CreateJob("convert");
    public EngineJob CreateJob(string operation) => _jobs.GetOrAdd(Guid.NewGuid().ToString("N"), id => new EngineJob { Id = id, Operation = operation });
    public bool TryGet(string id, out EngineJob? job) => _jobs.TryGetValue(id, out job);
    public bool TryCancel(string id, out EngineJob? job)
    {
        if (!TryGet(id, out job) || job is null || job.Status is "completed" or "failed" or "cancelled") return false;
        job.Cancellation.Cancel();
        return true;
    }

}
