using System.Globalization;
using System.IO;
using System.Text.Json;

namespace FixMyVid.Next;

internal sealed record MediaSegment(int Index, double Start, double End, bool Chapter, string Title, bool Manual = false, bool Precise = false)
{
    public double Duration => End - Start;
    public string FileName(string source) =>
        $"{Path.GetFileNameWithoutExtension(source)}_{(Manual ? "corte" : Chapter ? "cap" : "escena")}_{Index:00}.mkv";
}

internal sealed partial class RestorationEngine
{
    internal async Task<MediaSegment[]> AnalyzeSegmentsAsync(string source, bool scenesOnly, CancellationToken token)
    {
        using var probe = JsonDocument.Parse(await RunAsync(ffprobe,
            ["-v", "error", "-show_chapters", "-show_format", "-of", "json", source], token).ConfigureAwait(false));
        var root = probe.RootElement;
        var format = root.GetProperty("format");
        if (!TryTimestamp(format, "duration", out var duration) || duration <= 0 ||
            duration >= TimeSpan.MaxValue.TotalSeconds)
            throw new InvalidOperationException("The video needs a known duration.");
        if (!scenesOnly && root.TryGetProperty("chapters", out var chapters))
        {
            TryTimestamp(format, "start_time", out var origin);
            var ranges = chapters.EnumerateArray().Select(chapter =>
            {
                var hasStart = TryTimestamp(chapter, "start_time", out var start);
                var valid = TryTimestamp(chapter, "end_time", out var end) && hasStart;
                return (Start: Math.Clamp(start - origin, 0, duration), End: Math.Clamp(end - origin, 0, duration),
                    Title: chapter.TryGetProperty("tags", out var tags) ? Read(tags, "title") : "", Valid: valid);
            }).Where(range => range.Valid && range.End > range.Start).OrderBy(range => range.Start)
              .Select((range, index) => new MediaSegment(index + 1, range.Start, range.End, true, range.Title)).ToArray();
            if (ranges.Length > 0) return ranges;
        }
        var cuts = (await DetectScenesAsync(source, token).ConfigureAwait(false)).Where(cut => cut < duration - 1).ToArray();
        if (cuts.Length == 0) return [];
        double[] boundaries = [0, ..cuts, duration];
        return Enumerable.Range(1, boundaries.Length - 1)
            .Select(index => new MediaSegment(index, boundaries[index - 1], boundaries[index], false, $"Scene {index:00}")).ToArray();
    }

    internal async Task<string> ExportSegmentAsync(string source, MediaSegment segment, string folder, CancellationToken token)
    {
        if (!double.IsFinite(segment.Start) || !double.IsFinite(segment.End) || segment.Start < 0 ||
            segment.End <= segment.Start || segment.Index < 1)
            throw new InvalidOperationException("The selected segment has an invalid time range.");
        var name = Path.GetFileNameWithoutExtension(segment.FileName(source));
        var output = Path.Combine(folder, name + ".mkv");
        for (var counter = 1; File.Exists(output); counter++) output = Path.Combine(folder, $"{name}_{counter}.mkv");
        var staging = Directory.CreateDirectory(Path.Combine(folder, $".fixmyvid-segment-{Guid.NewGuid():N}"));
        try
        {
            var partial = segment.Precise
                ? await EncodePreciseCutAsync(source, segment, staging.FullName, token).ConfigureAwait(false)
                : await RemuxSegmentAsync(source, segment, staging.FullName, token).ConfigureAwait(false);
            var media = await InspectAsync(partial, token).ConfigureAwait(false);
            if (media.Width <= 0 || media.Duration <= 0) throw new InvalidOperationException("The segment contains no playable video.");
            await RunAsync(ffmpeg, ["-nostdin", "-v", "error", "-xerror", "-abort_on", "empty_output", "-i", partial,
                "-map", "0:V:0", "-frames:v", "1", "-f", "null", "-"], token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(partial, output);
            return output;
        }
        finally
        {
            MediaBridge.TryCleanStaging(staging);
        }
    }

    private async Task<string> EncodePreciseCutAsync(string source, MediaSegment segment, string staging, CancellationToken token)
    {
        var media = await InspectAsync(source, token).ConfigureAwait(false);
        if (segment.End > media.Duration + 0.001)
            throw new InvalidOperationException("The selected range extends beyond the source.");
        if (media.DolbyVision || media.Hdr10Plus)
            throw new InvalidOperationException("Use Copy streams to preserve dynamic HDR. Precise cut cannot retain Dolby Vision or HDR10+ metadata.");
        var partial = Path.Combine(staging, "precise.mkv");
        await RunAsync(ffmpeg, ["-nostdin", "-v", "error", "-xerror", "-n", "-ss", Seconds(segment.Start),
            "-i", source, "-t", Seconds(segment.Duration), "-map", "0:V:0", "-map", "0:a?",
            "-map_chapters", "-1", "-c:v", "ffv1", "-fps_mode", "passthrough", "-c:a", "flac", partial], token).ConfigureAwait(false);
        return partial;
    }

    // A direct multi-cut export shares one engine. Keep only the last successful index.
    internal sealed record KeyframeIndex(string Revision, double Duration, double[] Times);
    private KeyframeIndex? _lastIndex;

    internal async Task<KeyframeIndex> ReadKeyframesAsync(string source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var revision = AutomationStore.SourceStamp(new FileInfo(source))
            ?? throw new IOException("Cannot read the source revision.");
        if (_lastIndex is { } cached && cached.Revision == revision) return cached;
        using var probe = JsonDocument.Parse(await RunAsync(ffprobe,
            ["-v", "error", "-select_streams", "V:0", "-skip_frame", "nokey", "-show_frames", "-show_format",
                "-show_entries", "frame=best_effort_timestamp_time:format=start_time,duration", "-of", "json", source], token)
            .ConfigureAwait(false));
        var root = probe.RootElement;
        var format = root.GetProperty("format");
        TryTimestamp(format, "start_time", out var origin);
        if (!TryTimestamp(format, "duration", out var duration) || duration <= 0)
            throw new InvalidOperationException("The selected range extends beyond the source.");
        var keyframes = root.GetProperty("frames").EnumerateArray()
            .Select(frame => TryTimestamp(frame, "best_effort_timestamp_time", out var time) ? time - origin : double.NaN)
            .Where(double.IsFinite).Distinct().Order().ToArray();
        token.ThrowIfCancellationRequested();
        if (revision != AutomationStore.SourceStamp(new FileInfo(source)))
            throw new IOException("Source changed during keyframe analysis.");
        return _lastIndex = new(revision, duration, keyframes);
    }

    private async Task<string> RemuxSegmentAsync(string source, MediaSegment segment, string staging, CancellationToken token)
    {
        // Start on a decodable picture within the selection, avoiding earlier GOP pre-roll.
        var index = await ReadKeyframesAsync(source, token).ConfigureAwait(false);
        if (segment.End > index.Duration + 0.001)
            throw new InvalidOperationException("The selected range extends beyond the source.");
        var position = Array.BinarySearch(index.Times, segment.Start - 0.000001);
        if (position < 0) position = ~position;
        if (position == index.Times.Length || index.Times[position] >= segment.End)
            throw new InvalidOperationException($"Segment #{segment.Index:00} has no keyframe in range. Move In or Out, or select Precise.");
        var start = index.Times[position];
        var split = start > 0.000001;
        var partial = Path.Combine(staging, split ? "part-1.mkv" : "part-0.mkv");
        // Include the preceding GOP for the segment muxer, which splits on the chosen keyframe.
        var previous = position > 0 ? index.Times[position - 1] : 0;
        string[] seek = split && previous > 0 ? ["-ss", Seconds(Math.Max(0, previous - 0.001))] : [];
        string[] boundary = split ? ["-segment_times", Seconds(start), "-segment_time_delta", "0.000001"] : ["-segment_time", "2147483647"];
        await RunAsync(ffmpeg, ["-nostdin", "-v", "error", "-xerror", "-n", ..seek, "-copyts", "-start_at_zero",
            "-i", source, "-to", Seconds(segment.End), "-map", "0:V:0", "-map", "0:a?",
            "-map", "0:s?", "-map", "0:t?", "-map_chapters", "-1", "-c", "copy", "-f", "segment",
            ..boundary, "-reset_timestamps", "1",
            Path.Combine(staging, "part-%d.mkv")], token).ConfigureAwait(false);
        if (!File.Exists(partial)) throw new InvalidOperationException("The selected keyframe could not be remuxed.");
        return partial;
    }

    private static string Seconds(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}
