using System.IO;

namespace FixMyVid.Next;

internal enum WorkspaceArea { Conversion, Restoration, Split, WebExport, Queue, Logs }
internal sealed record WorkspaceLogEntry(DateTime Time, string Message);

internal static class StudioWorkspace
{
    public static string Duration(TimeSpan value) => $"{(long)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}";

    public static bool IsSameProgress(string previous, string current)
    {
        if (!previous.StartsWith("Working on ", StringComparison.Ordinal) || !current.StartsWith("Working on ", StringComparison.Ordinal))
            return false;
        var previousPercent = previous.LastIndexOf(" (", StringComparison.Ordinal);
        var currentPercent = current.LastIndexOf(" (", StringComparison.Ordinal);
        return previousPercent > 0 && currentPercent > 0 &&
            previous.AsSpan(0, previousPercent).SequenceEqual(current.AsSpan(0, currentPercent));
    }

    public static string? OutputFolder(WorkspaceArea area, IReadOnlyList<AnalysisItem> selection, string? libraryFolder)
    {
        if (selection is [var item]) return Path.GetDirectoryName(item.FilePath);
        if (area != WorkspaceArea.Conversion) return null;
        if (selection.Count == 0) return libraryFolder;
        var folders = selection.Select(file => Path.GetDirectoryName(file.FilePath)).Distinct(StringComparer.OrdinalIgnoreCase);
        return folders.Take(2).Count() > 1 ? "Beside each original" : folders.First();
    }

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
