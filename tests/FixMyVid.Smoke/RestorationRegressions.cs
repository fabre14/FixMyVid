using System.Diagnostics;
using System.IO;
using System.Text.Json;
using FixMyVid.Next;

internal static partial class Program
{
    private const string HdrTestFfmpeg = "FIXMYVID_SMOKE_FFMPEG_PROXY";
    private const string HdrTestArguments = "FIXMYVID_SMOKE_FFMPEG_ARGUMENTS";

    private static int HdrEncoderTestChild(string realFfmpeg, string[] arguments)
    {
        var trace = Environment.GetEnvironmentVariable(HdrTestArguments)!;
        File.WriteAllText(Path.Combine(trace, $"{Guid.NewGuid():N}.json"), JsonSerializer.Serialize(arguments));
        if (Environment.GetEnvironmentVariable(GpuTestCase) is { } scenario)
            return GpuEncoderTestChild(realFfmpeg, arguments, scenario);
        if (arguments.Contains("hevc_nvenc"))
        {
            if (arguments[^1] == "-") return 0; // Availability probe succeeds, regardless of the host GPU.
            var filter = Array.IndexOf(arguments, "-vf") + 1;
            if (!arguments[filter].Contains("hqdn3d", StringComparison.Ordinal))
            {
                Console.Error.WriteLine("Simulated NVENC rejection when initializing the real HDR source.");
                return 1;
            }
            // A successful hardware encode can still lose mastering metadata.
            arguments[filter] += ",sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA";
            var software = new List<string>();
            for (var i = 0; i < arguments.Length; i++)
            {
                if (arguments[i] is "-preset" or "-tune" or "-rc" or "-cq" or "-b:v") { i++; continue; }
                software.Add(arguments[i] switch { "hevc_nvenc" => "libx265", "p010le" => "yuv420p10le", _ => arguments[i] });
            }
            software.InsertRange(software.Count - 1, ["-preset", "ultrafast", "-x265-params", "pools=2:log-level=error"]);
            arguments = software.ToArray();
        }

        return RunFfmpegChild(realFfmpeg, arguments);
    }

    private static int RunFfmpegChild(string realFfmpeg, string[] arguments)
    {
        var pipeInput = arguments.Contains("pipe:0");
        var startInfo = new ProcessStartInfo(realFfmpeg)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = pipeInput, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
        using var child = Process.Start(startInfo)!;
        async Task FeedAsync()
        {
            using var destination = child.StandardInput.BaseStream;
            await Console.OpenStandardInput().CopyToAsync(destination);
        }
        var input = pipeInput ? FeedAsync() : Task.CompletedTask;
        Task.WhenAll(child.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput()),
            child.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError()), child.WaitForExitAsync()).GetAwaiter().GetResult();
        if (child.ExitCode == 0) input.GetAwaiter().GetResult();
        return child.ExitCode;
    }

    private static RestorationEngine EncoderProxy(string trace, string? scenario = null)
    {
        Directory.CreateDirectory(trace);
        return new RestorationEngine(Path.Combine(AppContext.BaseDirectory, "FixMyVid.Smoke.exe"), ffprobe,
            configureFfmpegProcess: info =>
            {
                info.Environment[HdrTestFfmpeg] = ffmpeg;
                info.Environment[HdrTestArguments] = trace;
                if (scenario is null) info.Environment.Remove(GpuTestCase);
                else info.Environment[GpuTestCase] = scenario;
            }, encoderProbeTimeout: TimeSpan.FromSeconds(60));
    }

    private static async Task<string[][]> ReadEncoderTraceAsync(string trace) =>
        await Task.WhenAll(Directory.EnumerateFiles(trace, "*.json").Select(async file =>
            JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(file))!));

    private static async Task RestorationRegressionWorkflow()
    {
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var folder = Directory.CreateDirectory(Path.Combine(work, "restoration-regressions")).FullName;
        foreach (var (order, label, selection) in new[]
        {
            ("top", "bff", FieldTreatment.TopFirst), ("bottom", "tff", FieldTreatment.BottomFirst)
        })
        {
            var source = Path.Combine(folder, $"{order}-actual.mkv");
            await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x240:r=50:d=1.5",
                "-vf", $"tinterlace=mode=interleave_{order},setfield={label}", "-c:v", "ffv1", source);
            var media = await engine.InspectAsync(source, CancellationToken.None);
            var request = new RestorationRequest(source, RestorationMode.Clean, 720, 0, null, Fields: selection);
            var restored = await engine.RestoreAsync(request, media, new InlineProgress(_ => { }), CancellationToken.None);
            var ignored = await engine.RestoreAsync(request with
            {
                Fields = selection == FieldTreatment.TopFirst ? FieldTreatment.BottomFirst : FieldTreatment.TopFirst
            }, media, new InlineProgress(_ => { }), CancellationToken.None);
            var parity = order == "top" ? "tff" : "bff";
            var reference = Path.Combine(folder, $"{order}-reference.mkv");
            await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0:V:0", "-vf",
                $"bwdif=mode=send_field:parity={parity}:deint=all,hqdn3d=1.5:1.0:3:2", "-c:v", "libx264",
                "-preset", "fast", "-crf", "18", "-pix_fmt", "yuv420p", "-threads:v", "4", "-fps_mode", "passthrough", reference);
            async Task<string[]> Hashes(string file) =>
                (await Run(ffmpeg, "-v", "error", "-i", file, "-map", "0:v:0", "-f", "framemd5", "-"))
                    .Split('\n').Where(line => line.Length > 0 && !line.StartsWith('#')).Select(line => line.Split(',')[^1].Trim()).ToArray();
            var frames = await Hashes(restored);
            Check(RestorationEngine.IsInterlaced(media) && frames.Length >= 70 &&
                frames.SequenceEqual(await Hashes(reference)) && !frames.SequenceEqual(await Hashes(ignored)),
                $"Manual {parity.ToUpperInvariant()} reproduces the correct field order despite the opposite header");
        }

        await VerifyHdrFallbackAsync(folder, engine);
    }

    private static async Task VerifyHdrFallbackAsync(string folder, RestorationEngine engine, bool isolated = false)
    {
        Directory.CreateDirectory(folder);
        const string master = "G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)";
        var hdrSource = Path.Combine(folder, "HDR10 anamorphic.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x240:r=24:d=1.5",
            "-vf", "zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p=bt2020:t=smpte2084:m=bt2020nc:r=limited,format=yuv420p10le,setsar=16/15",
            "-c:v", "libx265", "-x265-params",
            $"pools=4:log-level=error:range=limited:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:master-display={master}:max-cll=1000,400", hdrSource);
        var hdr = await engine.InspectAsync(hdrSource, CancellationToken.None);
        var trace = Path.Combine(folder, "fallback-commands");
        var proxy = EncoderProxy(trace);
        double?[] samples = isolated ? [0.1] : [0.1, null];
        RestorationMode[] modes = isolated ? [RestorationMode.Lanczos] : [RestorationMode.Lanczos, RestorationMode.Clean];
        foreach (var status in samples)
        foreach (var mode in modes)
        {
            var fallback = false;
            string? encoder = null;
            var output = await proxy.RestoreAsync(new(hdrSource, mode, 720, 0, status, Encoder: RestorationEncoder.Automatic, PreserveHdr: true),
                hdr, new InlineProgress(value =>
                {
                    fallback |= value.Status.StartsWith("Switching to software encoding", StringComparison.Ordinal);
                    encoder = value.Backend ?? encoder;
                }), CancellationToken.None);
            var result = await engine.InspectAsync(output, CancellationToken.None);
            var metadata = await Run(ffprobe, "-v", "error", "-select_streams", "v:0", "-read_intervals", "%+#8",
                "-show_frames", "-show_entries", "frame_side_data", "-of", "json", output);
            using var document = JsonDocument.Parse(metadata);
            var sideData = document.RootElement.GetProperty("frames").EnumerateArray()
                .SelectMany(frame => frame.TryGetProperty("side_data_list", out var items) ? items.EnumerateArray().ToArray() : []).ToArray();
            var mastering = sideData.FirstOrDefault(item => item.GetProperty("side_data_type").GetString() == "Mastering display metadata");
            var light = sideData.Where(item => item.GetProperty("side_data_type").GetString() == "Content light level metadata").ToArray();
            Check(fallback && encoder == "libx265" && result is { Hdr: true, TenBit: true, Codec: "hevc" } &&
                Math.Abs(hdr.Aspect - result.Aspect) < 0.001 && mastering.ValueKind == JsonValueKind.Object &&
                mastering.GetProperty("red_x").GetString() == "34000/50000" &&
                (mode == RestorationMode.Lanczos
                    ? result is { Width: 1024, Height: 720 } && light.Any(item => item.GetProperty("max_content").GetInt32() == 1000 &&
                        item.GetProperty("max_average").GetInt32() == 400)
                    : result is { Width: 320, Height: 240 } && light.All(item => item.GetProperty("max_content").GetInt32() == 0 &&
                        item.GetProperty("max_average").GetInt32() == 0)),
                $"Forced NVENC fallback retains the correct HDR10 metadata and geometry for {mode} {(status.HasValue ? "sample" : "full job")}");
        }
        var commands = await ReadEncoderTraceAsync(trace);
        var probes = commands.Where(args => Path.GetFileName(args[^1]) == "probe-hdr10.mkv").ToArray();
        var encodes = commands.Where(args => args.Contains("libx265")).ToArray();
        string Option(string[] args, string name) => args[Array.IndexOf(args, name) + 1];
        var expected = samples.Length * modes.Length;
        var availability = commands.Count(args => args.Contains("hevc_nvenc") && args[^1] == "-");
        string Signature(string[] args) => string.Join("\n",
            new[] { "-vf", "-color_range", "-colorspace", "-color_primaries", "-color_trc" }.Select(name => Option(args, name)));
        Check(availability == expected && probes.Length == expected && encodes.Length == expected &&
            probes.Select(Signature).Order(StringComparer.Ordinal).SequenceEqual(encodes.Select(Signature).Order(StringComparer.Ordinal)),
            "The HDR probe and software fallback share the picture filters and color parameters");
        if (isolated) return;

        string? automaticEncoder = null;
        var automatic = await engine.RestoreAsync(new(hdrSource, RestorationMode.Lanczos, 720, 0, null,
            Encoder: RestorationEncoder.Automatic, PreserveHdr: true), hdr,
            new InlineProgress(value => automaticEncoder = value.Backend ?? automaticEncoder), CancellationToken.None);
        var autoMedia = await engine.InspectAsync(automatic, CancellationToken.None);
        Check(automaticEncoder is "hevc_nvenc" or "libx265" && autoMedia is { Width: 1024, Height: 720, Hdr: true } &&
            Math.Abs(hdr.Aspect - autoMedia.Aspect) < 0.001,
            $"The real automatic {automaticEncoder} path retains anamorphic HDR10 at the expected display aspect");

        var estimates = new RestorationSampleEstimates();
        var example = new RestorationRequest(hdrSource, RestorationMode.Rife, 720, 0, 0);
        var timing = new RestorationSampleTiming(4, 0.025, 48, 2);
        var first = estimates.Add(example, "encoder-A", timing, 120);
        var second = estimates.Add(example with { SampleStart = 50 }, "encoder-A", timing with { SecondsPerFrame = 0.05 }, 120);
        var reset = estimates.Add(example with { SampleStart = 70 }, "encoder-B", timing, 120);
        Check(first!.Contains("Startup and finish ~6 s") && first.Contains("at the sample rate") &&
            second!.Contains("–") && second.Contains("at sampled rates") && !reset!.Contains("–"),
            "The estimate separates startup, projects effective FPS, and only combines timings from matching backends");
        var motion = new RestorationMetrics();
        var frame = new byte[1024 * 3];
        for (var i = 0; i < 30; i++) motion.ObserveRifeMotion(frame);
        Check(motion.MostlyLowMotion, "A static RIFE sample is identified from decoded pixels");
        for (var i = 0; i < 10; i++)
        {
            Array.Fill(frame, (byte)(i % 2 == 0 ? 255 : 0));
            motion.ObserveRifeMotion(frame);
        }
        Check(!motion.MostlyLowMotion, "Visible frame differences qualify a sample as variable");
    }
}
