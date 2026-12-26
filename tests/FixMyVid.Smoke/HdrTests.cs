using System.IO;
using FixMyVid.Next;
using System.Text.Json;

internal static partial class Program
{
    static async Task HdrIntegration(string sdrSource)
    {
        var hdr = Path.Combine(work, "HDR10 4K.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=3840x2160:r=2:d=1", "-i", sdrSource,
            "-map", "0:v", "-map", "1:a", "-map", "1:s", "-t", "1",
            "-vf", "zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p=bt2020:t=smpte2084:m=bt2020nc:r=limited,format=yuv420p10le",
            "-c:v", "libx265", "-preset", "ultrafast", "-threads", "2",
            "-x265-params", "pools=2:frame-threads=1:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:master-display=G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1):max-cll=1000,400",
            "-color_range", "tv", "-c:a", "copy", "-c:s", "copy", hdr);
        var sourceHash = System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(hdr));
        using var source = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-show_streams", "-of", "json", hdr));
        var sourceVideo = source.RootElement.GetProperty("streams")[0];
        Check(sourceVideo.GetProperty("color_transfer").GetString() == "smpte2084" && sourceVideo.GetProperty("width").GetInt32() == 3840, "Real HEVC 10-bit PQ/BT.2020 4K fixture");

        async Task Reject(string action, params string[] files)
        {
            var args = new List<string> { "-BridgeConvert", "-BridgeConversionType", action, "-BridgeFilePath" }; args.AddRange(files);
            var before = Directory.GetFiles(work, "*_fixed*.mkv").Length;
            try { using var unexpected = await Bridge(args.ToArray()); throw new Exception("Unsafe conversion accepted: " + action); }
            catch (InvalidOperationException ex)
            {
                Check(ex.Message.Contains("HDR", StringComparison.OrdinalIgnoreCase) && Directory.GetFiles(work, "*_fixed*.mkv").Length == before,
                    "Controlled refusal without outputs: " + action + " / " + Path.GetFileName(files.Last()));
            }
        }
        await Reject("VIDEO", hdr);
        await Reject("HDR10_SDR", sdrSource);
        await Reject("HDR10_SDR", hdr, sdrSource);
        await Reject("HDR10_SDR_HEVC", sdrSource);
        foreach (var action in new[] { "HDR10_SDR", "HDR10_SDR_1080", "HDR10_SDR_HEVC" })
        {
            using var preview = await Bridge("-BridgePreviewConvert", "-BridgeConversionType", action, "-BridgeFilePath", hdr);
            var plan = preview.RootElement.GetProperty("Plans")[0];
            var output = plan.GetProperty("OutputPath").GetString()!;
            Check(plan.GetProperty("Command").GetString()!.Contains("tonemap=") && !File.Exists(output), "HDR preview includes tone mapping without executing");
            using var done = await Bridge("-BridgeConvert", "-BridgeConversionType", action, "-BridgeFilePath", hdr);
            Check(done.RootElement.GetProperty("Converted").GetInt32() == 1, action + " conversion completed");
            using var result = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-show_streams", "-of", "json", output));
            var streams = result.RootElement.GetProperty("streams").EnumerateArray().ToArray();
            var video = streams.Single(x => x.GetProperty("codec_type").GetString() == "video");
            Check(video.GetProperty("width").GetInt32() == (action == "HDR10_SDR_1080" ? 1920 : 3840) && video.GetProperty("height").GetInt32() == (action == "HDR10_SDR_1080" ? 1080 : 2160), action + " keeps requested dimensions");
            var hevc = action == "HDR10_SDR_HEVC";
            Check(video.GetProperty("codec_name").GetString() == (hevc ? "hevc" : "h264") && video.GetProperty("pix_fmt").GetString() == (hevc ? "yuv420p10le" : "yuv420p") && video.GetProperty("color_transfer").GetString() == "bt709" && video.GetProperty("color_primaries").GetString() == "bt709" && video.GetProperty("color_space").GetString() == "bt709" && video.GetProperty("color_range").GetString() == "tv", action + " produces the requested codec and bit depth in SDR BT.709 limited range");
            if (hevc) Check(video.GetProperty("profile").GetString() == "Main 10" && video.GetProperty("r_frame_rate").GetString() == sourceVideo.GetProperty("r_frame_rate").GetString(), "HEVC output is Main10 and preserves frame rate");
            Check(streams.Count(x => x.GetProperty("codec_type").GetString() == "audio" && x.GetProperty("codec_name").GetString() == "ac3") == 2 && streams.Count(x => x.GetProperty("codec_type").GetString() == "subtitle") == 1, "HDR conversion retains both audio tracks and subtitles");
            using var frames = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-select_streams", "v:0", "-show_frames", "-of", "json", output));
            Check(!frames.RootElement.GetRawText().Contains("Mastering display metadata") && !frames.RootElement.GetRawText().Contains("Content light level") && !frames.RootElement.GetRawText().Contains("HDR Dynamic"), "Decoded SDR frames have no HDR mastering metadata");
            if (action == "HDR10_SDR")
            {
                var inputPixels = await Run(ffmpeg, "-v", "error", "-i", hdr, "-map", "0:v:0", "-frames:v", "1", "-pix_fmt", "yuv420p", "-f", "md5", "-");
                var outputPixels = await Run(ffmpeg, "-v", "error", "-i", output, "-map", "0:v:0", "-frames:v", "1", "-pix_fmt", "yuv420p", "-f", "md5", "-");
                Check(inputPixels != outputPixels, "Tone mapping changes image pixels, not just HDR tags");
            }
        }
        var custom = await QueuedMediaJobs.RunAsync(script, new QueueRecipe(JobKind.Conversion, hdr, work, "samsung_tizen_qled", false,
            Conversion: "HDR10_SDR_1080", Extras: new(true, true)), new Progress<RestorationProgress>(), CancellationToken.None);
        using var customProbe = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-show_streams", "-of", "json", custom));
        var customStreams = customProbe.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        Check(customStreams.Length == 3 && customStreams[0].GetProperty("color_transfer").GetString() == "bt709" &&
            customStreams.Skip(1).All(t => t.GetProperty("codec_name").GetString() == "ac3"), "One HDR to SDR job normalizes both audio tracks and removes subtitles");
        Check(sourceHash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(hdr))), "Original HDR10 file is unchanged");

        // A 100-nit neutral PQ patch must be expanded towards SDR white.
        // This catches a filter that only changes tags or performs a plain re-encode.
        var patch = Path.Combine(work, "PQ neutral patch.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "color=c=white:s=64x64:r=1:d=1",
            "-vf", "zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p=bt2020:t=smpte2084:m=bt2020nc:r=limited:npl=100,format=yuv420p10le",
            "-c:v", "ffv1", "-color_trc", "smpte2084", "-color_primaries", "bt2020", "-colorspace", "bt2020nc", "-color_range", "tv", patch);
        using var patchPreview = await Bridge("-BridgePreviewConvert", "-BridgeConversionType", "HDR10_SDR", "-BridgeFilePath", patch);
        var patchOutput = patchPreview.RootElement.GetProperty("Plans")[0].GetProperty("OutputPath").GetString()!;
        using var patchDone = await Bridge("-BridgeConvert", "-BridgeConversionType", "HDR10_SDR", "-BridgeFilePath", patch);
        async Task<double> MeanLuma(string file, string name)
        {
            var raw = Path.Combine(work, name + ".raw");
            await Run(ffmpeg, "-v", "error", "-i", file, "-map", "0:v:0", "-vf", "format=gray", "-frames:v", "1", "-f", "rawvideo", raw);
            return (await File.ReadAllBytesAsync(raw)).Average(value => (double)value);
        }
        var pqLuma = await MeanLuma(patch, "pq-luma");
        var sdrLuma = await MeanLuma(patchOutput, "sdr-luma");
        Check(sdrLuma > pqLuma + 30 && sdrLuma > 180 && sdrLuma < 255, $"PQ patch maps to brighter SDR luminance without clipping ({pqLuma:F1} -> {sdrLuma:F1})");
    }
}
