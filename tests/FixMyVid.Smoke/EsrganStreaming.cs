using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using FixMyVid.Next;

internal static partial class Program
{
    private static readonly RestorationMode[] EsrganModes = [RestorationMode.VideoAi, RestorationMode.AnimationAi];
    private const string EsrganBackend = "Real-ESRGAN · streaming";

    private static async Task EsrganBenchmarkAsync(bool streamingOnly, bool memoryStress)
    {
        if (RestorationTools.FindUpscaleStream() is not { } worker || RestorationTools.FindRifeStream() is null ||
            RestorationTools.Find(RestorationMode.VideoAi) is null)
            throw new InvalidOperationException("Stage the native workers and the verified Real-ESRGAN package.");
        await Run(worker, "--probe-esrgan");
        var source = await CreateBenchmarkSourceAsync();
        var expectedFrames = 576;
        if (memoryStress)
        {
            var repeated = Path.Combine(work, "Widescreen motion and texture repeated.mkv");
            await Run(ffmpeg, "-v", "error", "-stream_loop", "4", "-i", source, "-map", "0:v", "-c", "copy", repeated);
            source = repeated;
            expectedFrames *= 5;
            streamingOnly = true;
        }
        var native = new RestorationEngine(ffmpeg, ffprobe);
        var cli = new RestorationEngine(ffmpeg, ffprobe, () => null);
        var media = await native.InspectAsync(source, CancellationToken.None);
        var results = new List<object>();

        foreach (var mode in memoryStress ? [RestorationMode.AnimationAi] : EsrganModes)
        {
            var request = new RestorationRequest(source, mode, 720, 0, null, DoubleFps: true);
            async Task<(string File, RestorationMetrics Timing)> Measure(RestorationEngine engine, bool streaming)
            {
                var usesRife = false;
                var usesEsrgan = false;
                var timing = new RestorationMetrics(profile: true);
                var output = await engine.RestoreAsync(request, media, new InlineProgress(update =>
                {
                    usesRife |= update.Backend == "RIFE · streaming";
                    usesEsrgan |= update.Backend == EsrganBackend;
                }), CancellationToken.None, timing);
                var result = await engine.InspectAsync(output, CancellationToken.None);
                var frames = await CountEsrganFramesAsync(output);
                Check(usesRife && usesEsrgan == streaming && frames == expectedFrames && timing.OutputFrames == frames &&
                    result.Width == 1280 && result.Height == 540 && result.Fps == "48/1" && Math.Abs(result.Aspect - 1280d / 540) < 0.0001 &&
                    (streaming ? timing.PeakBatchBytes == 0 && timing.PngEncodeCpu == TimeSpan.Zero : timing.PeakBatchBytes > 0),
                    $"{mode} {(streaming ? "streaming" : "CLI")} produces {expectedFrames} frames at 1280 × 540 and 48 FPS with expected intermediate storage");
                CheckRestorationProfile(timing, streaming);
                return (output, timing);
            }

            (string File, RestorationMetrics Timing)? legacy = streamingOnly ? null : await Measure(cli, false);
            var modern = await Measure(native, true);
            double? ssim = null;
            if (legacy is { } reference)
            {
                var stats = await Run(ffmpeg, "-v", "error", "-i", reference.File, "-i", modern.File,
                    "-lavfi", "ssim=stats_file=-", "-an", "-f", "null", "-");
                var scores = Regex.Matches(stats, @"\bAll:([\d.]+)")
                    .Select(match => double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();
                Check(scores.Length == 576 && scores.Average() >= 0.95, $"{mode} maintains image fidelity against its own CLI output");
                ssim = scores.Average();
            }
            results.Add(new
            {
                Model = mode == RestorationMode.VideoAi ? "realesrgan-x4plus" : "realesr-animevideov3-x2",
                Frames = modern.Timing.OutputFrames, Ssim = ssim,
                Cli = legacy is { } comparison ? EsrganTiming(comparison.File, comparison.Timing) : null,
                Streaming = EsrganTiming(modern.File, modern.Timing)
            });
        }

        var path = Path.Combine(work, memoryStress ? "realesrgan-memory-stress.json" : "realesrgan-benchmark.json");
        var json = JsonSerializer.Serialize(new
        {
            Input = memoryStress ? "Five repeats of the 12 s benchmark fixture (60 s)" :
                "12 s of 720×304 at 24 FPS with deterministic motion and noise, seed 2048",
            Output = "1280×540 at 48 FPS, libx264 fast / CRF 18",
            Results = results,
            Notes = memoryStress ? "One extended streaming pass of the animation model, to observe working-set and dedicated-VRAM trends." : streamingOnly
                ? "One instrumented streaming pass per Real-ESRGAN model. Compare with the earlier paired benchmark on the same fixture and settings."
                : "One paired CLI and streaming pass per model. The same fixture and final encoding settings were used for each pair."
        }, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(path, json);
        Console.WriteLine(json);
        Console.WriteLine($"Benchmark saved at {path}");
    }

    private static object EsrganTiming(string output, RestorationMetrics timing) => new
    {
        File = Path.GetFileName(output),
        TotalSeconds = timing.Total.TotalSeconds,
        EffectiveOutputFramesPerSecond = timing.OutputFrames / timing.Total.TotalSeconds,
        timing.PeakBatchBytes, Profile = timing.Profiler?.Report()
    };

    private static void CheckRestorationProfile(RestorationMetrics metrics, bool streaming)
    {
        var report = metrics.Profiler?.Report() ?? throw new InvalidOperationException("Profiling was not started.");
        var decode = report.Stages.Single(stage => stage.Stage == "Source decoder");
        var encode = report.Stages.Single(stage => stage.Stage == "Final encoder");
        var rife = report.Stages.Single(stage => stage.Stage == "RIFE worker");
        var upscale = streaming ? report.Stages.Single(stage => stage.Stage == "Upscaler worker") : null;
        Check(report.SetupSeconds >= 0 && report.FinalizationSeconds >= 0 &&
            decode.ProcessSeconds > 0 && decode.FfmpegDecodeSeconds > 0 &&
            encode.ProcessSeconds > 0 && encode.FfmpegEncodeSeconds > 0 && encode.FfmpegFlushSeconds >= 0 &&
            rife.NativeLoadSeconds > 0 && rife.NativeInferenceSeconds > 0 && rife.InferredFrames == metrics.RifeInterpolated &&
            (streaming ? upscale is { NativeLoadSeconds: > 0, NativeInferenceSeconds: > 0 } &&
                upscale.InferredFrames == metrics.OutputFrames :
                report.Stages.Any(stage => stage is { Stage: "Upscaler CLI", ProcessSeconds: > 0, NativeInferenceSeconds: null }) &&
                report.Stages.Any(stage => stage is { Stage: "PNG adapter", ProcessSeconds: > 0 })),
            "Profile separates RIFE, upscaling, decoder, encoder and finalization with consistent counts");
        Check(report.PeakWorkingSetBytes > 0 && report.MemoryByStage.Length > 0 &&
            report.MemoryByStage.All(stage => stage.PeakWorkingSetBytes <= report.PeakWorkingSetBytes &&
                (stage.PeakDedicatedVideoBytes is null || stage.PeakDedicatedVideoBytes <= report.PeakDedicatedVideoBytes)) &&
            report.MemoryWindows.All(window => window.Samples > 0 && window.MedianWorkingSetBytes <= window.PeakWorkingSetBytes) &&
            (report.DedicatedVideoSamples == 0 ? report.PeakDedicatedVideoBytes is null && report.DedicatedVideoStatus is "Counter unavailable" or "No matching GPU process data" :
                report.PeakDedicatedVideoBytes >= 0 && report.DedicatedVideoStatus == "Sampled" &&
                report.MemoryWindows.All(window => window.PeakDedicatedVideoBytes is null ||
                    window.PeakDedicatedVideoBytes <= report.PeakDedicatedVideoBytes)),
            "Memory profile records RAM and either coherent dedicated VRAM samples or an explicit unavailable status");
    }

    private static async Task<int> CountEsrganFramesAsync(string output) =>
        int.Parse((await Run(ffprobe, "-v", "error", "-count_frames", "-select_streams", "v:0",
            "-show_entries", "stream=nb_read_frames", "-of", "csv=p=0", output)).Trim(), CultureInfo.InvariantCulture);

    private static async Task EsrganStreamingWorkflow()
    {
        if (RestorationTools.FindUpscaleStream() is not { } worker || RestorationTools.FindRifeStream() is not { } rife ||
            RestorationTools.Find(RestorationMode.VideoAi) is null) return;
        try { await Run(worker, "--probe-esrgan"); }
        catch (InvalidOperationException) { return; }

        var folder = Directory.CreateDirectory(Path.Combine(work, "esrgan-streaming")).FullName;
        var source = Path.Combine(folder, "cut-audio.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i",
            "color=black:s=128x72:r=2:d=1[dark];color=white:s=128x72:r=2:d=1[light];[dark][light]concat",
            "-f", "lavfi", "-i", "sine=frequency=1100:sample_rate=48000:duration=2",
            "-map", "0:v", "-map", "1:a", "-c:v", "libx264", "-c:a", "pcm_s16le", source);
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var media = await engine.InspectAsync(source, CancellationToken.None);
        var originalAudio = await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0:a", "-f", "framehash", "-");

        foreach (var mode in EsrganModes)
        foreach (var combined in new[] { false, true })
        {
            var metrics = new RestorationMetrics(profile: true);
            var streamed = false;
            var output = await engine.RestoreAsync(new(source, mode, 720, 0, null, DoubleFps: combined), media,
                new InlineProgress(value => streamed |= value.Backend == EsrganBackend), CancellationToken.None, metrics);
            var result = await engine.InspectAsync(output, CancellationToken.None);
            Check(streamed && metrics.PeakBatchBytes == 0 && metrics.PngEncodeCpu == TimeSpan.Zero &&
                result.Width == 1280 && result.Height == 720 && result.Aspect == 16d / 9 &&
                result.Fps == (combined ? "4/1" : "2/1") && await CountEsrganFramesAsync(output) == (combined ? 8 : 4),
                $"{mode} streams (RIFE={combined}) with exact frame count and aspect");
            if (combined) CheckRestorationProfile(metrics, streaming: true);
            var luma = Path.Combine(folder, $"{mode}-{combined}-cut-luma.raw");
            await Run(ffmpeg, "-v", "error", "-i", output, "-vf", "crop=2:2,format=gray", "-f", "rawvideo", luma);
            var pixels = await File.ReadAllBytesAsync(luma);
            var boundary = combined ? 16 : 8;
            Check((!combined || metrics.RifeCutRepeats == 1) && pixels.Length == boundary * 2 &&
                pixels[boundary - 4] < 30 && pixels[boundary] > 220, $"{mode} keeps luminance and the hard-cut timing");
            var audio = await Run(ffmpeg, "-v", "error", "-i", output, "-map", "0:a", "-f", "framehash", "-");
            Check(audio == originalAudio && Math.Abs(result.Duration - 2) <= 0.001, $"{mode} preserves decoded audio and timestamps");
        }

        foreach (var (location, mode) in new (string?, RestorationMode)[] { (null, RestorationMode.VideoAi), (rife, RestorationMode.AnimationAi) })
        {
            var cli = new RestorationEngine(ffmpeg, ffprobe, () => location);
            var metrics = new RestorationMetrics(profile: true);
            var output = await cli.RestoreAsync(new(source, mode, 720, 0, null, DoubleFps: true), media,
                new InlineProgress(_ => { }), CancellationToken.None, metrics);
            var result = await engine.InspectAsync(output, CancellationToken.None);
            Check(metrics.PeakBatchBytes > 0 && result.Width == 1280 && result.Height == 720 && result.Audio.Count == 1 &&
                await CountEsrganFramesAsync(output) == 8,
                $"{mode} CLI remains usable when the worker {(location is null ? "is missing" : "fails its probe")}");
            CheckRestorationProfile(metrics, streaming: false);
        }
    }
}
