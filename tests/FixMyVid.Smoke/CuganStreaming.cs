using System.Globalization;
using System.IO;
using FixMyVid.Next;

internal static partial class Program
{
    private static async Task CuganStreamingWorkflow()
    {
        if (RestorationTools.Find(RestorationMode.Cugan) is null || RestorationTools.FindUpscaleStream() is not { } worker ||
            RestorationTools.FindRifeStream() is not { } rife) return;
        try { await Run(worker, "--probe-cugan"); }
        catch (InvalidOperationException) { return; } // The optional executable might only contain SPAN.

        var folder = Directory.CreateDirectory(Path.Combine(work, "realcugan-streaming")).FullName;
        var source = Path.Combine(folder, "cut-audio.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i",
            "color=black:s=384x240:r=2:d=1[dark];color=white:s=384x240:r=2:d=1[light];[dark][light]concat,noise=alls=9:allf=t+u:all_seed=2048",
            "-f", "lavfi", "-i", "sine=frequency=1100:sample_rate=48000:duration=2",
            "-map", "0:v", "-map", "1:a", "-c:v", "libx264", "-c:a", "pcm_s16le", source);
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var media = await engine.InspectAsync(source, CancellationToken.None);
        var originalAudio = await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0:a", "-f", "framehash", "-");
        var denoiseHashes = new HashSet<string>();
        foreach (var (denoise, combine) in new[] { (-1, false), (0, false), (3, false), (-1, true) })
        {
            var native = false;
            var metrics = new RestorationMetrics(profile: true);
            var output = await engine.RestoreAsync(new(source, RestorationMode.Cugan, 720, 0, null, Denoise: denoise, DoubleFps: combine),
                media, new InlineProgress(value => native |= value.Backend == "Real-CUGAN · streaming"), CancellationToken.None, metrics);
            var result = await engine.InspectAsync(output, CancellationToken.None);
            var count = await Run(ffprobe, "-v", "error", "-count_frames", "-select_streams", "v:0",
                "-show_entries", "stream=nb_read_frames", "-of", "csv=p=0", output);
            Check(native && metrics.PeakBatchBytes == 0 && metrics.PngEncodeCpu == TimeSpan.Zero &&
                result.Width == 1152 && result.Height == 720 && result.Aspect == 1.6 && result.Fps == (combine ? "4/1" : "2/1") &&
                int.Parse(count.Trim(), CultureInfo.InvariantCulture) == (combine ? 8 : 4),
                $"Real-CUGAN streams 3× denoise {denoise} (RIFE={combine}) with exact frame count and aspect");
            var audio = await Run(ffmpeg, "-v", "error", "-i", output, "-map", "0:a", "-f", "framehash", "-");
            Check(audio == originalAudio && Math.Abs(result.Duration - 2) <= 0.001,
                "Real-CUGAN preserves decoded audio samples and timestamps");
            if (!combine)
            {
                denoiseHashes.Add(await Run(ffmpeg, "-v", "error", "-i", output, "-map", "0:v", "-f", "framehash", "-"));
                continue;
            }

            var luma = Path.Combine(folder, "cut-luma.raw");
            await Run(ffmpeg, "-v", "error", "-i", output, "-vf", "crop=2:2,format=gray", "-f", "rawvideo", luma);
            var pixels = await File.ReadAllBytesAsync(luma);
            Check(metrics.RifeCutRepeats == 1 && pixels.Length == 32 && pixels[12] < 30 && pixels[16] > 220,
                "Real-CUGAN preserves the RIFE hold at a hard cut and the next shot starts on time");
        }
        Check(denoiseHashes.Count == 3, "The three Real-CUGAN denoise modes produce distinct decoded output");

        foreach (var location in new string?[] { null, rife })
        {
            // RIFE is an executable that rejects the Real-CUGAN capability probe.
            var fallback = new RestorationEngine(ffmpeg, ffprobe, () => location);
            var profile = new RestorationMetrics(profile: true);
            var fallbackOutput = await fallback.RestoreAsync(new(source, RestorationMode.Cugan, 720, 0, null, DoubleFps: true),
                media, new InlineProgress(_ => { }), CancellationToken.None, profile);
            var result = await fallback.InspectAsync(fallbackOutput, CancellationToken.None);
            Check(profile.PeakBatchBytes > 0 && profile.OutputFrames == 8 && result.Width == 1152 && result.Height == 720 &&
                result.Fps == "4/1" && result.Audio.Count == 1,
                $"Real-CUGAN CLI remains usable when the worker {(location is null ? "is missing" : "fails its probe")}");
        }
    }
}
