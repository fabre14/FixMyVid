using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace FixMyVid.Next;

internal sealed partial class RestorationEngine
{
    internal async Task<HashSet<string>> FindWebEncodersAsync(CancellationToken token)
    {
        var output = await RunAsync(ffmpeg, ["-hide_banner", "-encoders"], token).ConfigureAwait(false);
        return Regex.Matches(output, @"(?m)^\s*[VA][A-Z.]{5}\s+(\S+)")
            .Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
    }

    internal static string? WebEncoder(string codec, IReadOnlySet<string> encoders) =>
        (codec switch
        {
            "H.264" => new[] { "libx264" },
            "HEVC" => ["libx265"],
            "VP9" => ["libvpx-vp9"],
            "AV1" => ["libaom-av1", "libsvtav1"],
            _ => Array.Empty<string>()
        }).FirstOrDefault(encoders.Contains);

    internal async Task<string> ExportWebAsync(string source, string destination, WebExportOptions options,
        IProgress<RestorationProgress> progress, CancellationToken token)
    {
        var media = await InspectAsync(source, token).ConfigureAwait(false);
        var encoders = await FindWebEncodersAsync(token).ConfigureAwait(false);
        var plan = WebExportPlan.Create(options, media);
        var encoder = WebEncoder(options.Codec, encoders)
            ?? throw new InvalidOperationException("The selected encoder is unavailable. Choose a supported codec.");
        var audioEncoder = options.Container == "webm" ? "libopus" : "aac";
        if (plan.AudioKbps > 0 && !encoders.Contains(audioEncoder))
            throw new InvalidOperationException($"FFmpeg lacks {audioEncoder}. Choose another container or disable audio.");
        string scale = options.MaxHeight == 0 ? "scale=trunc(iw/2)*2:trunc(ih/2)*2"
            : $"scale=w='min(iw,{options.MaxHeight * 16 / 9})':h='min(ih,{options.MaxHeight})':force_original_aspect_ratio=decrease:force_divisible_by=2";
        string[] speed = encoder switch
        {
            "libx264" or "libx265" => ["-preset", "fast"],
            "libvpx-vp9" or "libaom-av1" => ["-cpu-used", "5"],
            _ => ["-preset", "8"]
        };
        string[] common = ["-nostdin", "-v", "error", "-xerror", "-y",
            "-ss", options.StartSeconds.ToString("0.######", CultureInfo.InvariantCulture), "-i", source, "-t",
            plan.Seconds.ToString("0.######", CultureInfo.InvariantCulture), "-map", "0:V:0", "-map_chapters", "-1",
            "-vf", scale, "-pix_fmt", "yuv420p", "-c:v", encoder, ..speed];
        string[] audio = plan.AudioKbps > 0 ? ["-map", "0:a:0", "-c:a", audioEncoder, "-ac", "2", "-b:a", $"{plan.AudioKbps}k"] : ["-an"];
        string[] mux = options.Container is "mp4" or "mov" ? ["-movflags", "+faststart"] : [];
        string[] tag = options.Codec == "HEVC" && options.Container is "mp4" or "mov" ? ["-tag:v", "hvc1"] : [];
        var staging = Directory.CreateDirectory(Path.Combine(destination, $".fixmyvid-web-{Guid.NewGuid():N}"));
        var partial = Path.Combine(staging.FullName, $"output.{options.Container}");
        try
        {
            var rate = plan.VideoKbps;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                string[] quality = rate is int target ? ["-b:v", $"{target}k"] : encoder switch
                {
                    "libvpx-vp9" or "libaom-av1" => ["-crf", "32", "-b:v", "0"],
                    "libsvtav1" => ["-crf", "32"],
                    _ => ["-crf", "23"]
                };
                string[] pass = [];
                if (rate.HasValue && encoder != "libsvtav1")
                {
                    string[] Pass(int number) => encoder == "libx265"
                        ? ["-x265-params", $"pass={number}:stats=bitrate.stats"]
                        : ["-pass", number.ToString(CultureInfo.InvariantCulture), "-passlogfile", "bitrate"];
                    progress.Report(new("Measuring video bitrate · pass 1"));
                    await RunAsync(ffmpeg, [..common, ..quality, ..Pass(1), "-an", "-f", "null", "-"], token,
                        workingDirectory: staging.FullName).ConfigureAwait(false);
                    pass = Pass(2);
                }
                progress.Report(new(attempt > 0 ? "Retrying with a lower bitrate" : "Encoding web export"));
                await RunAsync(ffmpeg, [..common, ..quality, ..pass, ..audio, ..tag, ..mux, partial], token,
                    workingDirectory: staging.FullName).ConfigureAwait(false);
                var actual = new FileInfo(partial).Length;
                if (plan.MaxBytes is not long cap || actual <= cap)
                {
                    var result = await InspectAsync(partial, token).ConfigureAwait(false);
                    if (result.Width <= 0 || result.Duration <= 0) throw new InvalidOperationException("The export contains no playable video.");
                    token.ThrowIfCancellationRequested();
                    var baseName = Path.GetFileNameWithoutExtension(source) + "_web";
                    var output = Path.Combine(destination, $"{baseName}.{options.Container}");
                    for (var index = 1; File.Exists(output); index++)
                        output = Path.Combine(destination, $"{baseName}_{index}.{options.Container}");
                    File.Move(partial, output);
                    return output;
                }
                var reduced = (int)(rate!.Value * cap / (double)actual * 0.90);
                if (reduced < 80) break;
                rate = reduced;
            }
            throw new InvalidOperationException($"Output exceeds {options.MaxMegabytes} MB. Shorten the clip or raise the limit.");
        }
        finally
        {
            MediaBridge.TryCleanStaging(staging);
        }
    }
}
