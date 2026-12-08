using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace FixMyVid.Next;

internal sealed partial class RestorationEngine
{
    internal const int AllLoudnessTracks = -1;
    // Honor source gaps before the filter buffers and resamples its input.
    private const string LoudnessInput = "aresample=async=1:min_hard_comp=0.005,";
    private const string LoudnessTarget = "loudnorm=I=-23:LRA=11:TP=-1";

    private sealed record AudioFormat(int Channels, string Layout, string SampleRate, string Language, string Title,
        string Disposition, string StartTime);

    public async Task<string> NormalizeAudioAsync(string source, int track, IProgress<RestorationProgress> progress, CancellationToken token,
        string? outputDirectory = null)
    {
        var media = await InspectAsync(source, token).ConfigureAwait(false);
        var directory = outputDirectory ?? Path.GetDirectoryName(source)!;
        var partial = LoudnessPartial(directory);
        try
        {
            await NormalizeAudioTracksAsync(source, partial, track, media.Duration, progress, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var result = PublishOutput(partial, Path.Combine(directory, Path.GetFileNameWithoutExtension(source) + "_r128"), ".mkv");
            progress.Report(new("Ready", 100));
            return result;
        }
        finally { MediaBridge.TryDelete(partial); }
    }

    private static string LoudnessPartial(string directory) =>
        Path.Combine(directory, $".fixmyvid-loudness-{Guid.NewGuid():N}.mkv");

    private async Task NormalizeAudioTracksAsync(string source, string destination, int track, double duration,
        IProgress<RestorationProgress> progress, CancellationToken token)
    {
        var audio = await InspectAudioFormatsAsync(source, token).ConfigureAwait(false);
        var selected = LoudnessTracks(track, audio.Length);
        var settings = new List<string>();
        foreach (var index in selected)
        {
            var format = audio[index];
            if (format.Channels is < 1 or > 8 || Numeric(format.SampleRate) <= 0)
                throw new InvalidOperationException($"Audio track {index + 1} needs a supported sample rate and 1 to 8 channels for R128.");
            progress.Report(new($"Measuring loudness of audio track {index + 1}…"));
            var measurements = await MeasureLoudnessAsync(source, index, token).ConfigureAwait(false);
            if (measurements is null)
            {
                progress.Report(new($"Audio track {index + 1} has no measurable loudness. Copying that track…"));
                continue;
            }

            var (integrated, range, peak, threshold, offset) = measurements.Value;
            var filter = $"{LoudnessInput}{LoudnessTarget}:measured_I={Number(integrated)}:measured_LRA={Number(range)}:" +
                $"measured_TP={Number(peak)}:measured_thresh={Number(threshold)}:offset={Number(offset)}:linear=true," +
                $"aresample={format.SampleRate},asetpts=STARTPTS+N/SR/TB";
            settings.AddRange([$"-filter:a:{index}", filter, $"-c:a:{index}", "flac", $"-ar:a:{index}", format.SampleRate]);
        }

        // Setting the original disposition explicitly prevents the muxer from adding a default track.
        for (var index = 0; index < audio.Length; index++)
            settings.AddRange([$"-disposition:a:{index}", audio[index].Disposition]);

        await RunFfmpegAsync(["-copyts", "-i", source, "-map", "0", "-map_metadata", "0", "-map_chapters", "0",
            "-c", "copy", ..settings, "-avoid_negative_ts", "disabled", destination],
            duration, "Writing R128 audio and copying the other streams…", progress, token).ConfigureAwait(false);
        var written = await InspectAudioFormatsAsync(destination, token).ConfigureAwait(false);
        if (written.Length != audio.Length || audio.Zip(written).Any(pair =>
            pair.First.Channels != pair.Second.Channels ||
            (pair.First.Layout.Length > 0 && pair.First.Layout != "unknown" && pair.First.Layout != pair.Second.Layout) ||
            pair.First.SampleRate != pair.Second.SampleRate || pair.First.Language != pair.Second.Language ||
            pair.First.Title != pair.Second.Title || pair.First.Disposition != pair.Second.Disposition ||
            (pair.First.StartTime.Length > 0 && pair.Second.StartTime.Length > 0 &&
             Math.Abs(Numeric(pair.First.StartTime) - Numeric(pair.Second.StartTime)) > 0.002)))
            throw new InvalidDataException("R128 conversion could not verify the audio layout, metadata or start timestamps.");
    }

    private static int[] LoudnessTracks(int track, int count) =>
        count > 0 && track == AllLoudnessTracks ? Enumerable.Range(0, count).ToArray() :
        track >= 0 && track < count ? [track] : throw new InvalidOperationException("Select an available audio track for R128 normalization.");

    private async Task<AudioFormat[]> InspectAudioFormatsAsync(string path, CancellationToken token)
    {
        var json = await RunAsync(ffprobe, ["-v", "error", "-select_streams", "a", "-show_streams", "-of", "json", path],
            token).ConfigureAwait(false);
        using var probe = JsonDocument.Parse(json);
        return probe.RootElement.GetProperty("streams").EnumerateArray().Select(stream =>
        {
            stream.TryGetProperty("tags", out var tags);
            stream.TryGetProperty("disposition", out var dispositions);
            var active = dispositions.ValueKind == JsonValueKind.Object
                ? dispositions.EnumerateObject().Where(value => value.Value.GetInt32() != 0).Select(value => value.Name)
                : Enumerable.Empty<string>();
            var flags = string.Join("+", active);
            return new AudioFormat((int)Numeric(Read(stream, "channels")), Read(stream, "channel_layout"),
                Read(stream, "sample_rate"), Read(tags, "language"), Read(tags, "title"),
                flags.Length > 0 ? flags : "0", Read(stream, "start_time"));
        }).ToArray();
    }

    private async Task<(double Integrated, double Range, double Peak, double Threshold, double Offset)?> MeasureLoudnessAsync(
        string source, int track, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var process = Start(ffmpeg, ["-hide_banner", "-nostdin", "-nostats", "-v", "info", "-i", source,
            "-map", $"0:a:{track}", "-af", LoudnessInput + LoudnessTarget + ":print_format=json", "-f", "null", "-"]);
        using var stop = token.Register(() => Stop(process));
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await CheckExitAsync(process, errors, token).ConfigureAwait(false);
        await output.ConfigureAwait(false);
        var log = await errors.ConfigureAwait(false);
        var from = log.LastIndexOf('{');
        var to = log.LastIndexOf('}');
        if (from < 0 || to < from)
            throw new InvalidDataException($"FFmpeg did not report loudness for audio track {track + 1}.");
        using var measurements = JsonDocument.Parse(log[from..(to + 1)]);
        var values = new[] { "input_i", "input_lra", "input_tp", "input_thresh", "target_offset" }
            .Select(name => Read(measurements.RootElement, name)).ToArray();
        if (values[0] == "-inf") return null;
        if (values.Any(value => !double.TryParse(value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number)))
            throw new InvalidDataException($"FFmpeg reported invalid loudness measurements for audio track {track + 1}.");
        return (Numeric(values[0]), Numeric(values[1]), Numeric(values[2]), Numeric(values[3]), Numeric(values[4]));
    }
}
