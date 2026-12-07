using System.IO;
using FixMyVid.Next;

internal static partial class Program
{
    private static async Task PreCleanupWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "pre-cleanup")).FullName;
        var source = Path.Combine(folder, "noise-and-blocks.mkv");
        const string pattern = "nullsrc=s=320x180:r=24:d=2,geq=lum='if(lt(X,160),112,112+8*mod(floor(X/8)+floor(Y/8),2))':cb=128:cr=128,noise=alls=8:allf=t+u:all_seed=2048";
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", pattern,
            "-itsoffset", "0.125", "-f", "lavfi", "-i", "sine=frequency=550:sample_rate=48000:duration=1.875",
            "-map", "0:v", "-map", "1:a", "-c:v", "ffv1", "-c:a", "pcm_s16le", source);
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var media = await engine.InspectAsync(source, CancellationToken.None);
        var request = new RestorationRequest(source, RestorationMode.Lanczos, 720, 0, null);
        var progress = new InlineProgress(_ => { });
        var token = CancellationToken.None;

        Task<string> Hash(string path, string stream) =>
            Run(ffmpeg, "-v", "error", "-xerror", "-i", path, "-map", stream, "-f", "framehash", "-");

        async Task<double> NoiseVariance(string path, string label, int x = 160)
        {
            var raw = Path.Combine(folder, label + ".gray");
            await Run(ffmpeg, "-v", "error", "-i", path, "-vf", $"crop=80:80:{x}:160,format=gray",
                "-frames:v", "24", "-f", "rawvideo", raw);
            var pixels = await File.ReadAllBytesAsync(raw);
            var mean = pixels.Average(x => (double)x);
            return pixels.Average(x => Math.Pow(x - mean, 2));
        }

        var originalAudio = await Hash(source, "0:a");
        var baseline = await engine.RestoreAsync(request, media, progress, token);
        var explicitOff = await engine.RestoreAsync(request with { PreCleanup = PreCleanupMode.Off }, media, progress, token);
        var originalVideo = await Hash(baseline, "0:v:0");
        var previousFilter = Path.Combine(folder, "previous-lanczos.mkv");
        await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0:v:0", "-vf", "scale=1280:720:flags=lanczos,setsar=1",
            "-c:v", "libx264", "-preset", "fast", "-crf", "18", "-pix_fmt", "yuv420p", "-threads:v", "4",
            "-colorspace", "smpte170m", "-fps_mode", "passthrough", previousFilter);
        Check(request.PreCleanup == PreCleanupMode.Off && originalVideo == await Hash(explicitOff, "0:v:0") &&
            originalVideo == await Hash(previousFilter, "0:v:0"),
            "Default and explicit Off match the previous Lanczos chain frame for frame");

        var denoised = "";
        foreach (var filter in new[] { PreCleanupMode.Noise, PreCleanupMode.CompressionBlocks })
        {
            var timing = new RestorationMetrics(profile: true);
            var output = await engine.RestoreAsync(request with { PreCleanup = filter }, media, progress, token, timing);
            var picture = await engine.InspectAsync(output, token);
            Check(picture is { Width: 1280, Height: 720, Fps: "24/1" } && picture.Audio.Count == 1 &&
                await Hash(output, "0:a") == originalAudio && timing.OutputFrames == 48 &&
                timing.Total > TimeSpan.Zero && timing.Profiler?.Report().Stages.Any(stage => stage.Stage == "Final encoder") == true,
                $"{filter} pre-cleanup preserves geometry, cadence, delayed audio and profiling");
            Check(await Hash(output, "0:v:0") != originalVideo, $"{filter} pre-cleanup changes the decoded picture");
            if (filter == PreCleanupMode.Noise) denoised = output;
        }

        var before = await NoiseVariance(baseline, "noise-off");
        var after = await NoiseVariance(denoised, "noise-on");
        Check(after < before * 0.9, $"Mild pre-cleanup reduces luma variance on the noisy patch ({before:F2} → {after:F2})");

        var sampleRequest = request with { SampleStart = 0, PreCleanup = PreCleanupMode.Noise };
        var sample = await engine.RestoreAsync(sampleRequest, media, progress, token);
        var comparison = await engine.CompareSampleAsync(sampleRequest, media, sample, token);
        var left = await NoiseVariance(comparison, "comparison-original", 120);
        var right = await NoiseVariance(comparison, "comparison-restored", 1080);
        Check(right < left * 0.9, "The side-by-side preview keeps the original pane without pre-cleanup");

        if (RestorationTools.FindRifeStream() is not null || RestorationTools.Find(RestorationMode.Rife) is not null)
        {
            var timing = new RestorationMetrics(profile: true);
            var output = await engine.RestoreAsync(request with { Mode = RestorationMode.Rife, PreCleanup = PreCleanupMode.Noise },
                media, progress, token, timing);
            var restored = await engine.InspectAsync(output, token);
            Check(restored is { Width: 320, Height: 180, Fps: "48/1" } && timing.OutputFrames == 96 &&
                await Hash(output, "0:a") == originalAudio,
                "RIFE alone accepts pre-cleanup and preserves audio timestamps while doubling cadence");
        }
    }
}
