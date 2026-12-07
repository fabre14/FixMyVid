using System.IO;

namespace FixMyVid.Next;

internal enum WorkspaceArea { Files, Conversion, Restoration, Queue, Logs }
internal sealed record WorkspaceLogEntry(DateTime Time, string Message);
internal sealed record StudioAction(string Label, bool Enabled);

internal static class StudioWorkspace
{
    public static StudioAction Action(WorkspaceArea area, QuickActionState state, bool busy) => area switch
    {
        WorkspaceArea.Conversion => new("Advanced conversion", state.HasSelection),
        WorkspaceArea.Restoration => new("Restore and upscale", !busy && state.SingleFile),
        WorkspaceArea.Files => new(state.FixLabel, state.CanFix),
        _ => new("", false)
    };

    public static bool IsSameProgress(string previous, string current)
    {
        if (!previous.StartsWith("Working on ", StringComparison.Ordinal) || !current.StartsWith("Working on ", StringComparison.Ordinal))
            return false;
        var previousPercent = previous.LastIndexOf(" (", StringComparison.Ordinal);
        var currentPercent = current.LastIndexOf(" (", StringComparison.Ordinal);
        return previousPercent > 0 && currentPercent > 0 &&
            previous.AsSpan(0, previousPercent).SequenceEqual(current.AsSpan(0, currentPercent));
    }

    public static string? OutputFolder(WorkspaceArea area, IReadOnlyList<AnalysisItem> selection, string? libraryFolder) =>
        area == WorkspaceArea.Restoration
            ? selection is [var item] ? Path.GetDirectoryName(item.FilePath) : null
            : libraryFolder;

    public static bool HasFfmpeg(SettingsBridgeResponse? settings) =>
        settings is not null && File.Exists(settings.FfmpegDetected) && File.Exists(settings.FfprobeDetected);

    public static string Workers() => (RestorationTools.FindRifeStream() is not null, RestorationTools.FindUpscaleStream() is not null) switch
    {
        (true, true) => "RIFE + upscale",
        (true, false) => "RIFE",
        (false, true) => "Upscale",
        _ => "Not installed"
    };

    public static async Task<string> ProbeGpuAsync(SettingsBridgeResponse? settings)
    {
        if (!HasFfmpeg(settings)) return "—";
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var engine = new RestorationEngine(settings!.FfmpegDetected, settings.FfprobeDetected);
        try { return await engine.ProbeStudioEncoderAsync(limit.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (limit.IsCancellationRequested) { return "Unverified"; }
    }
}
