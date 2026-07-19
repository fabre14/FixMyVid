using System.Collections.Concurrent;

namespace FixMyVid.LocalEngine;

public sealed class JobStore
{
    private readonly ConcurrentDictionary<string, EngineJob> _jobs = new(StringComparer.Ordinal);

    public EngineJob CreateAnalysisJob() => _jobs.GetOrAdd(Guid.NewGuid().ToString("N"), id => new EngineJob { Id = id });
    public bool TryGet(string id, out EngineJob? job) => _jobs.TryGetValue(id, out job);
}
