using System.Text.Json;

namespace FixMyVid.Next;

internal enum HealthSeverity { OK, Warning, Error }
internal sealed record HealthFinding(HealthSeverity Severity, string Message);
internal sealed record MediaHealth(bool Deep, HealthFinding[] Findings)
{
    public HealthSeverity Severity => Findings.Select(item => item.Severity).DefaultIfEmpty(HealthSeverity.OK).Max();
    public string Summary => Findings.Length == 0 ? (Deep ? "Full scan passed" : "Sample scan passed") :
        string.Join(Environment.NewLine, Findings.Select(item => item.Message));
}

internal sealed partial class RestorationEngine
{
    internal async Task<MediaHealth> CheckHealthAsync(string path, bool deep, CancellationToken token)
    {
        var findings = new List<HealthFinding>();
        void Warn(string message) => findings.Add(new(HealthSeverity.Warning, message));
        void Error(string message) => findings.Add(new(HealthSeverity.Error, message));
        try
        {
            using var probe = JsonDocument.Parse(await RunAsync(ffprobe,
                ["-v", "error", "-show_error", "-show_streams", "-show_format", "-of", "json", path], token).ConfigureAwait(false));
            var root = probe.RootElement;
            var streams = root.GetProperty("streams").EnumerateArray().ToArray();
            var video = streams.FirstOrDefault(stream => Read(stream, "codec_type") == "video" &&
                (!stream.TryGetProperty("disposition", out var disposition) || Read(disposition, "attached_pic") != "1"));
            var audio = streams.Where(stream => Read(stream, "codec_type") == "audio").ToArray();
            if (video.ValueKind == JsonValueKind.Undefined && audio.Length == 0)
            {
                Error("No readable video or audio streams.");
                return new(deep, [..findings]);
            }

            var format = root.GetProperty("format");
            var duration = Numeric(Read(format, "duration"));
            var transfer = Read(video, "color_transfer");
            var primaries = Read(video, "color_primaries");
            if ((transfer is "smpte2084" or "arib-std-b67") &&
                (primaries != "bt2020" || Read(video, "color_space") is not ("bt2020nc" or "bt2020c")))
                Warn("HDR transfer is flagged but BT.2020 primaries or matrix are missing or inconsistent.");
            if (transfer == "smpte2084" && Read(video, "pix_fmt") is "yuv420p" or "yuvj420p" or "nv12")
                Warn("PQ HDR is flagged on an 8-bit picture.");
            foreach (var stream in streams)
            {
                var index = Read(stream, "index");
                if (Read(stream, "codec_name") is "" or "unknown" && Read(stream, "codec_type") is "video" or "audio" or "subtitle")
                    Warn($"Stream #{index} has an unidentified codec.");
                if (Read(stream, "codec_type") != "audio" || video.ValueKind == JsonValueKind.Undefined) continue;
                if (TryTimestamp(video, "start_time", out var videoStart) && TryTimestamp(stream, "start_time", out var audioStart) &&
                    Math.Abs(audioStart - videoStart) > 0.5)
                    Warn($"Audio #{index} starts {audioStart - videoStart:+0.00;-0.00} s relative to video.");
                if (TryStreamDuration(video, out var videoLength) && TryStreamDuration(stream, out var audioLength) &&
                    Math.Abs(audioLength - videoLength) > Math.Max(2, videoLength * 0.05))
                    Warn($"Audio #{index} duration differs from video ({audioLength:0.0} s vs {videoLength:0.0} s).");
            }

            // Cover beginning, middle and end in quick mode. Deep mode reads the full timeline.
            double[] offsets = deep || duration <= 30 ? [0] : [0, duration / 2, duration - 10];
            var recovered = new HashSet<string>();
            foreach (var offset in offsets)
            {
                string[] seek = offset > 0 ? ["-ss", Invariant(offset)] : [];
                string[] limit = deep ? [] : ["-t", offsets.Length == 1 ? "30" : "10"];
                string[] strict = ["-nostdin", "-v", "error", "-xerror", "-err_detect", "explode"];
                try
                {
                    await RunAsync(ffmpeg, [..strict, ..seek, "-i", path, ..limit, "-map", "0:V?", "-map", "0:a?", "-sn", "-dn", "-f", "null", "-"], token)
                        .ConfigureAwait(false);
                }
                catch (InvalidOperationException failure) when (failure.Message.Contains("ac3", StringComparison.OrdinalIgnoreCase)
                    && audio.Any(a => Read(a, "codec_name") == "ac3"))
                {
                    // Keep video and other codecs strict. A single damaged AC-3 packet can stop -xerror.
                    if (video.ValueKind != JsonValueKind.Undefined)
                        await RunAsync(ffmpeg, [..strict, ..seek, "-i", path, ..limit, "-map", "0:V", "-f", "null", "-"], token).ConfigureAwait(false);
                    var recoveredHere = false;
                    foreach (var track in audio)
                    {
                        var id = Read(track, "index");
                        try
                        {
                            await RunAsync(ffmpeg, [..strict, ..seek, "-i", path, ..limit, "-map", $"0:{id}", "-f", "null", "-"], token).ConfigureAwait(false);
                        }
                        catch (InvalidOperationException) when (Read(track, "codec_name") == "ac3")
                        {
                            try
                            {
                                await RunAsync(ffmpeg, ["-nostdin", "-v", "error", "-max_error_rate", "0.01", "-abort_on", "empty_output",
                                    ..seek, "-i", path, ..limit, "-map", $"0:{id}", "-f", "null", "-"], token).ConfigureAwait(false);
                            }
                            catch (InvalidOperationException)
                            {
                                Error($"AC-3 audio #{id} failed to decode near {offset:0.#} s. Check playback or exclude this track in Media tracks.");
                                return new(deep, [..findings]);
                            }
                            recoveredHere = true;
                            if (recovered.Add(id))
                                Warn($"AC-3 audio #{id} decoded with packet errors. Listen for dropouts or exclude this track in Media tracks.");
                        }
                    }
                    if (!recoveredHere) throw;
                }
            }
            foreach (var stream in audio)
            {
                var index = Read(stream, "index");
                string[] limit = deep ? [] : ["-t", "30"];
                string[] policy = recovered.Contains(index) ? ["-max_error_rate", "0.01", "-abort_on", "empty_output"] : ["-xerror"];
                using var process = Start(ffmpeg, ["-nostdin", "-nostats", "-hide_banner", "-v", "info", ..policy, "-i", path, ..limit,
                    "-map", $"0:{index}", "-af", "volumedetect", "-f", "null", "-"]);
                using var cancellation = token.Register(() => Stop(process));
                var log = process.StandardError.ReadToEndAsync();
                await CheckExitAsync(process, log, token).ConfigureAwait(false);
                var peak = System.Text.RegularExpressions.Regex.Match(await log.ConfigureAwait(false), @"max_volume:\s+(-?[\d.]+) dB");
                if (peak.Success && TryNumber(peak.Groups[1].Value, out var level) && level <= -60)
                    Warn($"Audio #{index} is effectively silent {(deep ? "throughout the scan" : "in the first 30 s")} (peak ≤ −60 dBFS).");
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or KeyNotFoundException)
        {
            var lines = ex.Message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            var detail = string.Join(" ", lines.TakeLast(4));
            Error($"Read or decode failed. {detail[..Math.Min(detail.Length, 800)]}");
        }
        return new(deep, [..findings]);
    }

    private static bool TryStreamDuration(JsonElement stream, out double duration)
    {
        if (TryTimestamp(stream, "duration", out duration) && duration > 0) return true;
        if (!stream.TryGetProperty("tags", out var tags) ||
            !TimeSpan.TryParse(Read(tags, "DURATION"), System.Globalization.CultureInfo.InvariantCulture, out var end))
            return false;
        TryTimestamp(stream, "start_time", out var start);
        duration = end.TotalSeconds - start;
        return duration > 0;
    }

    private static bool TryTimestamp(JsonElement stream, string name, out double value) => TryNumber(Read(stream, name), out value);

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value)
        && double.IsFinite(value);

    private static string Invariant(double value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}
