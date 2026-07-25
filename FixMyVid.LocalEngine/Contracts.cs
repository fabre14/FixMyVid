using System.Text.Json;
using System.Text.Json.Serialization;

namespace FixMyVid.LocalEngine;

public sealed record AnalyzeRequest(string Folder, string? ProfileId, bool IncludeSubfolders = true);
public sealed record ConversionRequest(string Folder, string[] FilePaths, string? ProfileId, string? ConversionType = null, string ResourceMode = "balanced");
public sealed record RecoveryRequest(string Folder, string[] FilePaths);
public sealed record TrackInspectRequest(string Folder, string[] FilePaths, string? ProfileId);
public sealed record TrackApplyRequest(string Folder, string[] FilePaths, string? ProfileId, int[] VideoPositions, int[] AudioPositions, int[] SubtitlePositions, bool ConvertAudio = false, bool ConvertVideo = false);
public sealed record LanguageProfileRequest(string Folder, string[] FilePaths, string? ProfileId, string[] AudioLanguages, bool KeepOtherAudio, bool KeepBestAudio, bool RemoveAllSubtitles, bool KeepAllSubtitles, string[] SubtitleLanguages, bool KeepOtherSubtitles, bool ConvertAudio = false);
public sealed record SubtitleEmbedRequest(string Folder, string[] FilePaths, string? ProfileId, string UploadId, string Language = "eng", bool ReplaceAllSubtitles = false);
public sealed record SubtitleBatchRequest(string Folder, string[] FilePaths, string? ProfileId, string UploadId, string Language = "eng", bool ReplaceAllSubtitles = false);
public sealed record SubtitleExtractRequest(string Folder, string[] FilePaths, string? ProfileId, int[] SubtitlePositions, bool ConvertToSrt = false);
public sealed record ManualRenameRequest(string Folder, string[] FilePaths, string SeriesName, string RenameFormat = "NumberAndFileTitle");
public sealed record SeriesSearchRequest(string Provider, string SeriesName);
public sealed record OnlineRenameRequest(string Folder, string[] FilePaths, string SeriesName, string Provider, string ProviderShowId);
public sealed record SettingsRequest(string? FfmpegPath, string? FfprobePath, bool? PostConversionValidation, string? OpenSubtitlesApiKey, bool ClearOpenSubtitlesApiKey = false);
public sealed record OpenSubtitlesSearchRequest(string Folder, string FilePath, string Language = "eng");
public sealed record OpenSubtitlesDownloadRequest(string Folder, string FilePath, int FileId, string Language = "eng", bool Forced = false, bool HearingImpaired = false);
public sealed record ConversionProgress(int Index, int Total, string? Path, int FilePercent);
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
    public ConversionProgress? Progress { get; set; }
    [JsonIgnore]
    public CancellationTokenSource Cancellation { get; } = new();
}
