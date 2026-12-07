using System.IO;
using FixMyVid.Next;

internal static partial class Program
{
    private static async Task CropWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "crop-bars")).FullName;
        var source = Path.Combine(folder, "letterbox.mkv");
        var pillar = Path.Combine(folder, "pillarbox.mkv");
        var variable = Path.Combine(folder, "variable.mkv");
        var full = Path.Combine(folder, "full-frame.mkv");
        var hdrPath = Path.Combine(folder, "letterbox-hdr.mkv");
        var token = CancellationToken.None;
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var progress = new InlineProgress(_ => { });
        const string letterbox = "testsrc2=s=320x144:r=24:d=6,pad=320:180:0:18:black";
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", letterbox +
            ",drawbox=color=black:t=fill:enable='lt(t,0.65)',drawbox=color=white:t=fill:enable='gt(t,5.5)',setsar=16/15",
            "-itsoffset", "0.125", "-f", "lavfi", "-i", "sine=frequency=550:sample_rate=48000:duration=5.875",
            "-map", "0:v", "-map", "1:a", "-c:v", "ffv1", "-c:a", "pcm_s16le", source);
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=192x180:r=24:d=6,pad=320:180:64:0:black",
            "-c:v", "ffv1", pillar);
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", letterbox +
            ",drawbox=color=white:t=fill:enable='between(t,2.3,3.8)'", "-c:v", "ffv1", variable);
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x180:r=24:d=6", "-c:v", "ffv1", full);
        var media = await engine.InspectAsync(source, token);
        var crop = await engine.DetectCropAsync(source, media, token);
        Check(crop == new VideoCrop(320, 144, 0, 18), "Interior sections accept persistent letterbox despite a black start and full-frame ending");
        Check(await engine.DetectCropAsync(pillar, await engine.InspectAsync(pillar, token), token) == new VideoCrop(192, 180, 64, 0),
            "Crop detection finds paired pillarbox bars with even edges");
        Check(await engine.DetectCropAsync(variable, await engine.InspectAsync(variable, token), token) is null &&
            await engine.DetectCropAsync(full, await engine.InspectAsync(full, token), token) is null,
            "The detector declines variable aspect ratios and sources with full-frame content");
        Check(await engine.DetectCropAsync(source, media with { Rotated = true }, token) is null,
            "The detector declines rotated pictures before considering coded coordinates");

        Task<string> Hash(string path, string stream) =>
            Run(ffmpeg, "-v", "error", "-xerror", "-i", path, "-map", stream, "-f", "framehash", "-");

        var baseline = new RestorationRequest(source, RestorationMode.Clean, 720, 0, null);
        var before = await engine.RestoreAsync(baseline, media, progress, token);
        var off = await engine.RestoreAsync(baseline with { Crop = null }, media, progress, token);
        Check((await engine.InspectAsync(before, token)) is { Width: 320, Height: 180 } &&
            await Hash(before, "0:v:0") == await Hash(off, "0:v:0"),
            "Detection leaves the full frame and decoded video unchanged until the crop is selected");

        var originalAudio = await Hash(source, "0:a");
        var request = new RestorationRequest(source, RestorationMode.Lanczos, 720, 0, null, Crop: crop, CropOnly: true);
        var cropped = await engine.RestoreAsync(request, media, progress, token);
        var actual = await engine.InspectAsync(cropped, token);
        Check(actual is { Width: 320, Height: 144, Fps: "24/1" } && Math.Abs(actual.Aspect - 64d / 27) < 0.0001 &&
            await Hash(cropped, "0:a") == originalAudio,
            "Crop conversion keeps even dimensions, sample aspect, video cadence and delayed audio samples and timestamps");

        var scaled = await engine.RestoreAsync(request with { CropOnly = false, PreCleanup = PreCleanupMode.Noise }, media, progress, token);
        var scaledMedia = await engine.InspectAsync(scaled, token);
        Check(scaledMedia is { Width: 1280, Height: 540, Fps: "24/1" } && Math.Abs(scaledMedia.Aspect - 64d / 27) < 0.0001 &&
            await Hash(scaled, "0:a") == originalAudio,
            "Restoration sizes the cropped picture without stretching and keeps the audio aligned");
        var sampleRequest = request with { SampleStart = 0.8 };
        var sample = await engine.RestoreAsync(sampleRequest, media, progress, token);
        var compare = await engine.CompareSampleAsync(sampleRequest, media, sample, token);
        var comparison = await engine.InspectAsync(compare, token);
        Check(comparison.Width % 4 == 0 && comparison.Height % 2 == 0 && comparison.Fps == "24/1" &&
            Math.Abs(comparison.Aspect - 2 * actual.Aspect) < 0.01,
            "Crop samples support a side-by-side comparison at the cropped cadence and display aspect");

        if (RestorationTools.FindRifeStream() is not null || RestorationTools.Find(RestorationMode.Rife) is not null)
        {
            var timing = new RestorationMetrics();
            var interpolated = await engine.RestoreAsync(request with { CropOnly = false, Mode = RestorationMode.Rife },
                media, progress, token, timing);
            Check((await engine.InspectAsync(interpolated, token)) is { Width: 320, Height: 144, Fps: "48/1" } &&
                timing.OutputFrames == 288 && await Hash(interpolated, "0:a") == originalAudio,
                "RIFE receives cropped frames and preserves exact doubled cadence and audio");
        }

        const string master = "G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)";
        await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0", "-c", "copy", "-c:v", "libx265",
            "-vf", "zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p=bt2020:t=smpte2084:m=bt2020nc:r=limited,format=yuv420p10le",
            "-x265-params",
            $"pools=2:log-level=error:range=limited:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:master-display={master}:max-cll=1000,400", hdrPath);
        var hdr = await engine.InspectAsync(hdrPath, token);
        var hdrCrop = await engine.DetectCropAsync(hdrPath, hdr, token);
        Check(hdrCrop is { X: 0, Width: 320 } && hdrCrop.Value.Y is >= 14 and <= 18 &&
            hdrCrop.Value.Height == 180 - 2 * hdrCrop.Value.Y,
            "HDR10 detection rounds conservatively around the encoded bar edges");
        var hdrOutput = await engine.RestoreAsync(request with { Source = hdrPath, Crop = hdrCrop, PreserveHdr = true, Encoder = RestorationEncoder.Automatic },
            hdr, progress, token);
        var hdrResult = await engine.InspectAsync(hdrOutput, token);
        var metadata = await Run(ffprobe, "-v", "error", "-select_streams", "v:0", "-read_intervals", "%+#12",
            "-show_frames", "-show_entries", "frame_side_data", "-of", "json", hdrOutput);
        Check(hdrResult is { Width: 320, Fps: "24/1", Hdr: true, TenBit: true, Matrix: "bt2020nc", Transfer: "smpte2084" } &&
            hdrResult.Height == hdrCrop!.Value.Height &&
            Math.Abs(hdrResult.Aspect - (320d / hdrCrop.Value.Height) * 16 / 15) < 0.0001 &&
            metadata.Contains("Mastering display metadata", StringComparison.Ordinal) && metadata.Contains("Content light level metadata", StringComparison.Ordinal) &&
            await Hash(hdrOutput, "0:a") == await Hash(hdrPath, "0:a"),
            "Cropping preserves verified HDR10 mastering, content light metadata and delayed audio");
    }
}
