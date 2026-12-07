using System.IO;
using FixMyVid.Next;

internal static partial class Program
{
    private static async Task RestorationVideoWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "restoration-video")).FullName;
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var interlaced = Path.Combine(folder, "Interlaced.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x180:r=50:d=1.5",
            "-vf", "tinterlace=mode=interleave_top", "-c:v", "libx264", "-flags", "+ilme+ildct", "-top", "1", interlaced);
        var fields = await engine.InspectAsync(interlaced, CancellationToken.None);
        Check(RestorationEngine.IsInterlaced(fields) && fields.Fps == "25/1", "The interlaced fixture contains 25 frames and 50 fields per second");
        var request = new RestorationRequest(interlaced, RestorationMode.Clean, 720, 0, 0.2, Cleanup: CleanupMode.CompressionBlocks);
        var sample = await engine.RestoreAsync(request, fields, new InlineProgress(_ => { }), CancellationToken.None);
        var sampleMedia = await engine.InspectAsync(sample, CancellationToken.None);
        Check(sampleMedia is { Width: 320, Height: 180, Fps: "50/1", FieldOrder: "progressive" },
            "Picture cleanup keeps resolution and preserves 50-field motion as 50p");
        var comparison = await engine.CompareSampleAsync(request, fields, sample, CancellationToken.None);
        var comparisonMedia = await engine.InspectAsync(comparison, CancellationToken.None);
        Check(comparisonMedia.Width == 1920 && comparisonMedia.Height == 540 && comparisonMedia.Fps == "50/1" &&
            Math.Abs(comparisonMedia.Duration - sampleMedia.Duration) < 0.1, "The side-by-side video matches the requested sample interval and cadence");
        var sameRate = await engine.RestoreAsync(request with { Deinterlace = DeinterlaceMode.KeepFrameRate, Cleanup = CleanupMode.Banding },
            fields, new InlineProgress(_ => { }), CancellationToken.None);
        Check((await engine.InspectAsync(sameRate, CancellationToken.None)) is { Fps: "25/1", FieldOrder: "progressive" },
            "Keep source frame rate produces 25p from interlaced input");

        var mislabeled = Path.Combine(folder, "Progressive label.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=640x360:r=50:d=4",
            "-vf", "tinterlace=mode=interleave_top,setfield=prog", "-c:v", "ffv1", mislabeled);
        var falseLabel = await engine.InspectAsync(mislabeled, CancellationToken.None);
        var diagnosis = await engine.DiagnoseFieldsAsync(mislabeled, falseLabel, CancellationToken.None);
        Check(falseLabel.FieldOrder == "progressive" && diagnosis == FieldDiagnosis.TopFirst, "Multiple windows detect top fields despite a progressive label");
        var corrected = await engine.RestoreAsync(new(mislabeled, RestorationMode.Clean, 720, 0, 0.1),
            falseLabel with { Diagnosis = diagnosis }, new InlineProgress(_ => { }), CancellationToken.None);
        Check((await engine.InspectAsync(corrected, CancellationToken.None)) is { Fps: "50/1", FieldOrder: "progressive" },
            "The field diagnosis applies bwdif even when the file flags claim progressive");

        var telecine = Path.Combine(folder, "3-2 telecine.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x240:r=24000/1001",
            "-frames:v", "125", "-vf", "telecine=pattern=23", "-c:v", "ffv1", telecine);
        var telecineMedia = await engine.InspectAsync(telecine, CancellationToken.None);
        Check(await engine.DiagnoseFieldsAsync(telecine, telecineMedia, CancellationToken.None) == FieldDiagnosis.Telecine,
            "Repeated fields reveal 3:2 telecine even when labeled progressive");
        var recovered = await engine.RestoreAsync(new(telecine, RestorationMode.Clean, 720, 0, null,
            Fields: FieldTreatment.InverseTelecine), telecineMedia, new InlineProgress(_ => { }), CancellationToken.None);
        Check((await engine.InspectAsync(recovered, CancellationToken.None)) is { Fps: "24000/1001", FieldOrder: "progressive" },
            "Inverse telecine recovers 23.976 FPS before restoration");
        var telecineCleanup = await engine.RestoreAsync(new(telecine, RestorationMode.Lanczos, 720, 0, null,
            Fields: FieldTreatment.InverseTelecine, PreCleanup: PreCleanupMode.CompressionBlocks),
            telecineMedia, new InlineProgress(_ => { }), CancellationToken.None);
        Check((await engine.InspectAsync(telecineCleanup, CancellationToken.None)) is { Fps: "24000/1001", FieldOrder: "progressive" },
            "Deblocking after inverse telecine preserves 23.976 FPS");

        foreach (var hdr in new[] { false, true })
        {
            var source = Path.Combine(folder, hdr ? "Verified HDR10.mkv" : "10-bit SDR.mkv");
            var color = hdr ? ("bt2020", "smpte2084", "bt2020nc") : ("bt709", "bt709", "bt709");
            var staticHdr = hdr ? ":master-display=G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1):max-cll=1000,400" : "";
            await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x180:r=24:d=1.2",
                "-vf", $"zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p={color.Item1}:t={color.Item2}:m={color.Item3}:r=limited,format=yuv420p10le",
                "-c:v", "libx265", "-x265-params",
                $"pools=4:log-level=error:range=limited:colorprim={color.Item1}:transfer={color.Item2}:colormatrix={color.Item3}{staticHdr}", source);
            var media = await engine.InspectAsync(source, CancellationToken.None);
            Check(media.TenBit && media.Hdr == hdr, $"The {(hdr ? "HDR10" : "SDR")} fixture has verified 10-bit color");
            if (hdr)
            {
                var rejected = false;
                try { RestorationEngine.PrepareVideo(media, DeinterlaceMode.Automatic, false); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected, "HDR10 tone mapping requires explicit opt-in");
                try
                {
                    await engine.RestoreAsync(new(source, RestorationMode.Lanczos, 720, 0, 0,
                        PreserveHdr: true, PreCleanup: PreCleanupMode.Noise), media, new InlineProgress(_ => { }), CancellationToken.None);
                    throw new Exception("FAIL: Pre-cleanup ran in the HDR10 preservation path");
                }
                catch (InvalidOperationException ex) when (ex.Message.Contains("Pre-cleanup", StringComparison.Ordinal))
                {
                    Check(true, "Keep HDR10 rejects the SDR pre-cleanup option");
                }
                var toneMapped = await engine.RestoreAsync(new(source, RestorationMode.Lanczos, 720, 0, 0,
                    ConvertHdr: true, PreCleanup: PreCleanupMode.Noise), media, new InlineProgress(_ => { }), CancellationToken.None);
                Check((await engine.InspectAsync(toneMapped, CancellationToken.None)) is
                    { Hdr: false, TenBit: false, Matrix: "bt709", Transfer: "bt709", Fps: "24/1" },
                    "Pre-cleanup processes HDR10 after an explicit conversion to SDR");
                foreach (var (preserveMode, device) in new[] { (RestorationMode.Lanczos, RestorationEncoder.Software), (RestorationMode.Clean, RestorationEncoder.Automatic) })
                {
                    var keep = new RestorationRequest(source, preserveMode, 720, 0, 0, Encoder: device, PreserveHdr: true);
                    var hdrCopy = await engine.RestoreAsync(keep, media, new InlineProgress(_ => { }), CancellationToken.None);
                    var restoredHdr = await engine.InspectAsync(hdrCopy, CancellationToken.None);
                    Check(restoredHdr is { Hdr: true, TenBit: true, Codec: "hevc", Matrix: "bt2020nc", Transfer: "smpte2084" },
                        $"{preserveMode} retains verified HDR10 in HEVC Main 10");
                    if (preserveMode == RestorationMode.Lanczos)
                    {
                        var compare = await engine.CompareSampleAsync(keep, media, hdrCopy, CancellationToken.None);
                        Check((await engine.InspectAsync(compare, CancellationToken.None)) is { Hdr: false, Matrix: "bt709" },
                            "An HDR10 comparison converts both panes to the same SDR preview");
                    }
                }
            }
            string? encoder = null;
            var result = await engine.RestoreAsync(new(source, RestorationMode.Clean, 720, 0, 0.15,
                ConvertHdr: hdr, Encoder: RestorationEncoder.Automatic, Codec: hdr ? RestorationCodec.Hevc : RestorationCodec.H264),
                media, new InlineProgress(progress => encoder = progress.Backend ?? encoder), CancellationToken.None);
            var prepared = await engine.InspectAsync(result, CancellationToken.None);
            var codec = await Run(ffprobe, "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=codec_name", "-of", "csv=p=0", result);
            Check(prepared is { Width: 320, Height: 180, Hdr: false, TenBit: false, Matrix: "bt709", Transfer: "bt709" } &&
                encoder is not null && codec.Trim() == (hdr ? "hevc" : "h264"),
                $"{(hdr ? "HDR10 tone mapping" : "10-bit SDR dithering")} produces 8-bit SDR through {encoder}");
            var mode = hdr ? RestorationMode.Fsrcnnx : RestorationMode.Dnn;
            if (RestorationTools.Find(mode) is not null)
            {
                var upscale = await engine.RestoreAsync(new(source, mode, 720, 0, 0.1, ConvertHdr: hdr),
                    media, new InlineProgress(_ => { }), CancellationToken.None);
                Check((await engine.InspectAsync(upscale, CancellationToken.None)) is
                    { Width: 1280, Height: 720, Hdr: false, TenBit: false, Matrix: "bt709", Transfer: "bt709", Primaries: "bt709" },
                    $"{mode} keeps the prepared SDR color through AI upscale");
            }
        }
    }
}
