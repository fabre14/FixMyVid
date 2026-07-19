using System.Text.Json;

namespace FixMyVid.LocalEngine;

public sealed record AnalyzeRequest(string Folder, string? ProfileId, bool IncludeSubfolders = true);
public sealed record ProfileSummary(string Id, string Brand, string Family, string Name);

public sealed class EngineJob
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Operation { get; init; } = "analyze";
    public string Status { get; set; } = "queued";
    public DateTimeOffset SubmittedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? Error { get; set; }
    public JsonElement? Result { get; set; }
}
