using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using FixMyVid.Next;

internal static partial class Program
{
    private const string GpuTestCase = "FIXMYVID_SMOKE_GPU_CASE";
    private const string GpuMastering = "G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)";

    private static int GpuEncoderTestChild(string realFfmpeg, string[] args, string scenario)
    {
        var index = Array.IndexOf(args, "-c:v");
        var encoder = index < 0 ? "" : args[index + 1];
        if (!encoder.EndsWith("_nvenc", StringComparison.Ordinal) && !encoder.EndsWith("_qsv", StringComparison.Ordinal) &&
            !encoder.EndsWith("_amf", StringComparison.Ordinal))
            return RunFfmpegChild(realFfmpeg, args);
        var synthetic = args[^1] == "-";
        var fragment = Path.GetFileName(args[^1]) is "probe-sdr.mkv" or "probe-hdr10.mkv";
        if (scenario != "missing" && synthetic) return 0;
        if (scenario is "late" or "early" && fragment)
        {
            var hdr = encoder.StartsWith("hevc", StringComparison.Ordinal) && args.Contains("p010le");
            var converted = new List<string>();
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] is "-preset" or "-tune" or "-rc" or "-cq" or "-b:v") { i++; continue; }
                converted.Add(i == index + 1 ? encoder.StartsWith("hevc", StringComparison.Ordinal) ? "libx265" : "libx264" :
                    args[i] == "p010le" ? "yuv420p10le" : args[i]);
            }
            if (hdr)
                converted.InsertRange(converted.Count - 1, ["-x265-params",
                    $"pools=2:log-level=error:hdr10=1:master-display={GpuMastering}:max-cll=1000,400"]);
            return RunFfmpegChild(realFfmpeg, converted.ToArray());
        }
        if (scenario is "late" or "early" && !synthetic && !fragment)
        {
            // Leave an incomplete output and let the upstream renderer finish its writes.
            if (scenario == "late" && args.Contains("pipe:0")) Console.OpenStandardInput().CopyTo(Stream.Null);
            File.WriteAllText(args[^1], "incomplete hardware output");
        }
        Console.Error.WriteLine($"[{encoder}] Simulated hardware encoder failure ({scenario}).");
        return 1;
    }

    private static async Task GpuEncodingWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "gpu-encoding")).FullName;
        var source = Path.Combine(folder, "motion-and-audio.mkv");
        var hdrSource = Path.Combine(folder, "motion-and-audio-hdr.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x180:r=24:d=2",
            "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=2",
            "-itsoffset", "0.125", "-f", "lavfi", "-i", "sine=frequency=880:sample_rate=48000:duration=1.875",
            "-map", "0:v", "-map", "1:a", "-map", "2:a", "-c:v", "libx264", "-pix_fmt", "yuv420p",
            "-vf", "setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709",
            "-x264-params", "colorprim=bt709:transfer=bt709:colormatrix=bt709",
            "-c:a", "pcm_s16le", "-metadata:s:a:0", "language=spa", "-metadata:s:a:1", "language=eng", source);
        await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0", "-c", "copy", "-c:v", "libx265", "-vf",
            "zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p=bt2020:t=smpte2084:m=bt2020nc:r=limited,format=yuv420p10le",
            "-x265-params",
            $"pools=2:log-level=error:range=limited:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:master-display={GpuMastering}:max-cll=1000,400",
            hdrSource);

        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var proxy = new RestorationEngine(Path.Combine(AppContext.BaseDirectory, "FixMyVid.Smoke.exe"), ffprobe);
        var trace = Path.Combine(folder, "gpu-commands.jsonl");
        var previousProxy = Environment.GetEnvironmentVariable(HdrTestFfmpeg);
        var previousTrace = Environment.GetEnvironmentVariable(HdrTestArguments);
        var previousCase = Environment.GetEnvironmentVariable(GpuTestCase);
        var initial = await File.ReadAllBytesAsync(source);
        var initialHdr = await File.ReadAllBytesAsync(hdrSource);

        async Task<string> HashAudio(string file) =>
            await Run(ffmpeg, "-v", "error", "-xerror", "-i", file, "-map", "0:a", "-f", "framehash", "-");

        async Task Verify(RestorationEngine selected, RestorationCodec codec, bool hdr, bool combined, string? scenario, PreCleanupMode preCleanup = PreCleanupMode.Off)
        {
            var input = hdr ? hdrSource : source;
            var media = await engine.InspectAsync(input, CancellationToken.None);
            var events = new ConcurrentQueue<RestorationProgress>();
            if (scenario is not null)
            {
                await File.WriteAllTextAsync(trace, "");
                Environment.SetEnvironmentVariable(HdrTestFfmpeg, ffmpeg);
                Environment.SetEnvironmentVariable(HdrTestArguments, trace);
                Environment.SetEnvironmentVariable(GpuTestCase, scenario);
            }
            string output;
            try
            {
                output = await selected.RestoreAsync(new(input, RestorationMode.Lanczos, 720, 0, null,
                    DoubleFps: combined, Encoder: RestorationEncoder.Automatic, Codec: codec, PreserveHdr: hdr,
                    PreCleanup: preCleanup),
                    media, new InlineProgress(update => events.Enqueue(update)), CancellationToken.None);
            }
            finally
            {
                Environment.SetEnvironmentVariable(HdrTestFfmpeg, previousProxy);
                Environment.SetEnvironmentVariable(HdrTestArguments, previousTrace);
                Environment.SetEnvironmentVariable(GpuTestCase, previousCase);
            }

            var format = codec == RestorationCodec.Hevc ? "hevc" : "h264";
            var fallback = format == "hevc" ? "libx265" : "libx264";
            var actual = events.Last(update => update.Status.StartsWith("Output encoder", StringComparison.Ordinal)).Backend;
            if (scenario is not null)
            {
                var history = (await File.ReadAllLinesAsync(trace)).Select(line => JsonSerializer.Deserialize<string[]>(line)!).ToArray();
                var sourceProbes = history.Count(args => Path.GetFileName(args[^1]) is "probe-sdr.mkv" or "probe-hdr10.mkv");
                var attempts = history.Count(args => args.Contains(format + "_nvenc") && Path.GetFileName(args[^1]).StartsWith(".fixmyvid-restoration-", StringComparison.Ordinal));
                Check(actual == fallback && (scenario switch
                {
                    "missing" => sourceProbes == 0 && attempts == 0,
                    "fragment" => sourceProbes == 3 && attempts == 0 &&
                        new[] { "_nvenc", "_qsv", "_amf" }.All(suffix => history.Any(args => args.Contains(format + suffix))),
                    _ => sourceProbes == 1 && attempts == 1 && events.Any(update =>
                        update.Status.StartsWith("Hardware encoding failed", StringComparison.Ordinal))
                }), $"{format} chooses {fallback} for simulated GPU failure at {scenario} (HDR10={hdr}, RIFE={combined})");
                if (preCleanup == PreCleanupMode.Noise && combined)
                {
                    var decoders = history.Where(args => args.Contains("rawvideo") && args[^1] == "pipe:1").ToArray();
                    Check(decoders.Length == 2 && decoders.All(args =>
                        args[Array.IndexOf(args, "-vf") + 1].StartsWith("hqdn3d=1.5:1.0:3:2,fps=", StringComparison.Ordinal)),
                        "The GPU attempt and software retry both keep pre-cleanup ahead of RIFE");
                }
            }
            else
                Check(actual == fallback || new[] { "_nvenc", "_qsv", "_amf" }.Select(suffix => format + suffix).Contains(actual),
                    $"Automatic source-fragment encode selects {actual} (HDR10={hdr})");

            var result = await engine.InspectAsync(output, CancellationToken.None);
            var frames = await Run(ffmpeg, "-v", "error", "-xerror", "-i", output, "-map", "0:v", "-f", "framehash", "-");
            var languages = await Run(ffprobe, "-v", "error", "-select_streams", "a", "-show_entries",
                "stream_tags=language", "-of", "csv=p=0", output);
            Check(new FileInfo(output).Length > 0 && result is { Width: 1280, Height: 720 } &&
                result.Codec == format && result.Fps == (combined ? "48/1" : "24/1") &&
                frames.Split('\n').Count(line => line.Length > 0 && !line.StartsWith('#')) == (combined ? 96 : 48) &&
                result.Audio.Count == 2 && languages.Trim().Replace("\r", "") == "spa\neng" &&
                await HashAudio(output) == await HashAudio(input) && !Directory.EnumerateFiles(folder, ".fixmyvid-restoration-*").Any(),
                $"{actual} produces a decodable complete {format} with matching frames, both audio tracks and timestamps");
            if (hdr)
            {
                var metadata = await Run(ffprobe, "-v", "error", "-select_streams", "v:0", "-read_intervals", "%+#12",
                    "-show_frames", "-show_entries", "frame_side_data", "-of", "json", output);
                using var document = JsonDocument.Parse(metadata);
                var fields = document.RootElement.GetProperty("frames").EnumerateArray()
                    .SelectMany(frame => frame.TryGetProperty("side_data_list", out var items) ? items.EnumerateArray().ToArray() : []).ToArray();
                Check(result is { Hdr: true, TenBit: true, Matrix: "bt2020nc", Transfer: "smpte2084" } &&
                    fields.Any(field => field.TryGetProperty("red_x", out var red) && red.GetString() == "34000/50000") &&
                    fields.Any(field => field.TryGetProperty("max_content", out var cll) && cll.GetInt32() == 1000 &&
                        field.GetProperty("max_average").GetInt32() == 400), $"{actual} preserves HDR10 mastering and light metadata");
            }
            else
                Check(result is { Hdr: false, Matrix: "bt709", Transfer: "bt709" }, $"{actual} preserves SDR BT.709");
        }

        await Verify(engine, RestorationCodec.H264, false, false, null);
        await Verify(engine, RestorationCodec.Hevc, false, false, null);
        await Verify(engine, RestorationCodec.Hevc, true, false, null);
        await Verify(proxy, RestorationCodec.H264, false, false, "missing");
        await Verify(proxy, RestorationCodec.Hevc, false, false, "fragment");
        await Verify(proxy, RestorationCodec.H264, false, RestorationTools.FindRifeStream() is not null, "early");
        if (RestorationTools.FindRifeStream() is not null)
            await Verify(proxy, RestorationCodec.H264, false, true, "late", PreCleanupMode.Noise);
        await Verify(proxy, RestorationCodec.Hevc, false, false, "late");
        await Verify(proxy, RestorationCodec.Hevc, true, false, "late");
        Check(initial.SequenceEqual(await File.ReadAllBytesAsync(source)) &&
            initialHdr.SequenceEqual(await File.ReadAllBytesAsync(hdrSource)), "Hardware attempts and software retries preserve the original files");
    }
}
