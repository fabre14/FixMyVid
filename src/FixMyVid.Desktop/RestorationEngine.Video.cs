using System.Diagnostics;
using System.IO;
using System.IO.Pipes;

namespace FixMyVid.Next;

internal enum DeinterlaceMode { Automatic, KeepFrameRate }
internal enum CleanupMode { Noise, CompressionBlocks, Banding }
internal enum PreCleanupMode { Off, CompressionBlocks, Noise }
internal enum RestorationEncoder { Software, Automatic }
internal enum RestorationCodec { H264, Hevc }

internal sealed partial class RestorationEngine
{
    internal static bool IsInterlaced(RestorationMedia media) => media.FieldOrder is "tt" or "bb" or "tb" or "bt";

    internal static bool CanToneMap(RestorationMedia media) => media.Hdr && !media.DolbyVision &&
        media.Transfer == "smpte2084" && media.Primaries == "bt2020" && media.Matrix == "bt2020nc" && media.Range == "tv";

    private const string HdrToSdr =
        "zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=mobius:param=0.3:desat=2," +
        "zscale=t=bt709:m=bt709:r=limited:dither=error_diffusion,format=yuv420p," +
        "sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL," +
        "sidedata=mode=delete:type=DYNAMIC_HDR_PLUS,";

    internal static (RestorationMedia Media, string Filter) PrepareVideo(RestorationMedia media, DeinterlaceMode mode, bool convertHdr,
        bool preserveHdr = false, FieldTreatment fields = FieldTreatment.Automatic)
    {
        var filter = "";
        var parity = FieldParity(media, fields);
        if (fields == FieldTreatment.InverseTelecine)
        {
            if (!IsNtscTelecineRate(media))
                throw new InvalidOperationException("Inverse telecine requires 29.97 FPS input.");
            // Apply frame matching before decimation. Explicit opt-in is required for this cadence change.
            filter = "fieldmatch,decimate,";
            media = media with { FieldOrder = "progressive", Fps = "24000/1001" };
        }
        else if (parity.Length > 0)
        {
            var doubleRate = mode == DeinterlaceMode.Automatic && Ratio(media.Fps, '/') > 0;
            filter = $"bwdif=mode={(doubleRate ? "send_field" : "send_frame")}:parity={parity}:deint=all,";
            media = media with { FieldOrder = "progressive", Fps = doubleRate ? DoubleRate(media.Fps) : media.Fps };
        }
        if (media.Hdr)
        {
            if (!CanToneMap(media))
                throw new InvalidOperationException("Picture restoration requires SDR or verified HDR10. Use Audio to clean a track in this file.");
            if (preserveHdr)
                return (media, filter);
            if (!convertHdr)
                throw new InvalidOperationException("Enable Convert HDR10 to SDR to restore this picture.");
            return (media with { Hdr = false, TenBit = false, Matrix = "bt709", Primaries = "bt709", Transfer = "bt709", Range = "tv" },
                filter + HdrToSdr);
        }
        if (media.TenBit)
        {
            // Preserve the source color metadata while dithering the supported SDR processing input.
            filter += "zscale=dither=error_diffusion,format=yuv420p,";
            media = media with { TenBit = false };
        }
        return (media, filter);
    }

    private static string CleanupFilter(CleanupMode mode) => mode switch
    {
        CleanupMode.CompressionBlocks => "deblock=filter=weak:block=8",
        CleanupMode.Banding => "deband=1thr=0.008:2thr=0.008:3thr=0.008:range=12",
        _ => "hqdn3d=1.5:1.0:3:2"
    };

    internal static bool SupportsPreCleanup(RestorationMode mode, bool preserveHdr) =>
        !preserveHdr && mode != RestorationMode.Clean && !RestorationTools.IsAudio(mode);

    private static string PreCleanupFilter(PreCleanupMode mode) => mode switch
    {
        PreCleanupMode.CompressionBlocks => CleanupFilter(CleanupMode.CompressionBlocks),
        PreCleanupMode.Noise => CleanupFilter(CleanupMode.Noise),
        _ => throw new InvalidOperationException("Choose a supported pre-cleanup filter.")
    };

    private static string[] Encode(string name, params string[] settings) =>
        ["-c:v", name, ..settings, "-pix_fmt", "yuv420p", "-threads:v", "4"];

    private async Task<string[]> SelectEncoderAsync(RestorationRequest request, int width, int height, string fps,
        IProgress<RestorationProgress> progress, CancellationToken token,
        Func<string[], CancellationToken, Task>? verifySource = null)
    {
        var hdr = request.PreserveHdr;
        var hevc = hdr || request.Codec == RestorationCodec.Hevc;
        string[] software = hdr ? ["-c:v", "libx265", "-preset", "fast", "-crf", "20", "-profile:v", "main10",
            "-x265-params", "pools=4", "-pix_fmt", "yuv420p10le", "-threads:v", "4"] :
            hevc ? Encode("libx265", "-preset", "fast", "-crf", "20", "-x265-params", "pools=4") :
            EncodeVideo;
        var label = hevc ? "HEVC" : "H.264";
        if (request.Encoder == RestorationEncoder.Automatic)
        {
            var codec = hevc ? "hevc" : "h264";
            string[][] candidates = hdr
            ? [["-c:v", "hevc_nvenc", "-preset", "p5", "-tune", "hq", "-rc", "vbr", "-cq", "21", "-b:v", "0",
                "-profile:v", "main10", "-pix_fmt", "p010le"]]
            :
            [
                Encode(codec + "_nvenc", "-preset", "p5", "-tune", "hq", "-rc", "vbr", "-cq", "21", "-b:v", "0"),
                Encode(codec + "_qsv", "-preset", "medium", "-global_quality", "22"),
                Encode(codec + "_amf", "-quality", "quality", "-rc", "cqp", "-qp_i", "20", "-qp_p", "22")
            ];
            foreach (var candidate in candidates)
            {
                progress.Report(new($"Testing {label} encoder · {candidate[1]}…"));
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(encoderProbeTimeout ?? TimeSpan.FromSeconds(8));
                try
                {
                    var rate = Ratio(fps, '/') > 0 ? fps : "25";
                    await RunAsync(ffmpeg, ["-hide_banner", "-nostdin", "-v", "error", "-f", "lavfi", "-i",
                        $"testsrc2=s={width}x{height}:r={rate}", "-frames:v", "3", ..candidate, "-f", "null", "-"],
                        timeout.Token).ConfigureAwait(false);
                    if (verifySource is not null)
                    {
                        progress.Report(new($"Testing {label} on the source · {candidate[1]}…"));
                        using var sourceTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                        sourceTimeout.CancelAfter(encoderProbeTimeout ?? TimeSpan.FromSeconds(15));
                        await verifySource(candidate, sourceTimeout.Token).ConfigureAwait(false);
                    }
                    progress.Report(new($"Output encoder · {candidate[1]}", Backend: candidate[1]));
                    return candidate;
                }
                catch (Exception ex) when (!token.IsCancellationRequested && ex is InvalidOperationException or InvalidDataException or OperationCanceledException) { }
            }
        }
        progress.Report(new($"Output encoder · {software[1]}", Backend: software[1]));
        return software;
    }

    internal async Task<string> ProbeStudioEncoderAsync(CancellationToken token)
    {
        var encoder = await SelectEncoderAsync(new("", RestorationMode.Lanczos, 720, 0, null,
            Encoder: RestorationEncoder.Automatic), 640, 360, "24", new Progress<RestorationProgress>(), token).ConfigureAwait(false);
        return encoder[1] switch
        {
            "h264_nvenc" => "NVENC",
            "h264_qsv" => "Quick Sync",
            "h264_amf" => "AMF",
            _ => "Software"
        };
    }

    private sealed class HardwareEncodingException(string message, Exception inner) : InvalidOperationException(message, inner);

    private static bool IsHardwareEncoder(string name) =>
        name.EndsWith("_nvenc", StringComparison.Ordinal) || name.EndsWith("_qsv", StringComparison.Ordinal) ||
        name.EndsWith("_amf", StringComparison.Ordinal);

    private static bool IsHardwareEncodeFailure(string[] args, string log)
    {
        var option = Array.IndexOf(args, "-c:v");
        if (option < 0 || !IsHardwareEncoder(args[option + 1])) return false;
        var encoder = args[option + 1];
        return log.Split('\n').Any(line =>
            line.Contains("error while opening encoder", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("could not open encoder", StringComparison.OrdinalIgnoreCase) ||
            line.Contains(encoder, StringComparison.OrdinalIgnoreCase) &&
                new[] { "error", "fail", "not supported", "no capable", "device lost", "cannot" }
                    .Any(marker => line.Contains(marker, StringComparison.OrdinalIgnoreCase)));
    }

    private static string[] PngInput(string fps) =>
        ["-f", "image2pipe", "-framerate", fps, "-c:v", "png", "-i", "pipe:0"];

    private static string[] PipeTracks(string source, bool sample) => sample
        ? ["-map", "0:v:0", "-map_chapters", "-1"]
        : ["-i", source, "-map", "0:v:0", "-map", "1:a?", "-map", "1:s?", "-map", "1:t?",
            "-map_chapters", "1", "-map_metadata", "1"];

    private static string Matrix(RestorationMedia media) => media.Matrix switch
    {
        "bt709" or "bt470bg" or "smpte170m" or "smpte240m" or "bt2020nc" => media.Matrix,
        _ => media.Height > 576 ? "bt709" : "smpte170m"
    };

    private static string[] ColorTags(RestorationMedia media, bool limited = true)
    {
        var arguments = new List<string> { "-colorspace", Matrix(media) };
        if (limited) arguments.AddRange(["-color_range", "tv"]);
        else if (media.Range is "tv" or "pc") arguments.AddRange(["-color_range", media.Range]);
        if (media.Primaries is not ("" or "unknown" or "reserved")) arguments.AddRange(["-color_primaries", media.Primaries]);
        if (media.Transfer is not ("" or "unknown" or "reserved")) arguments.AddRange(["-color_trc", media.Transfer]);
        return arguments.ToArray();
    }

    private static string ScaleMatrix(RestorationMedia media) => Matrix(media) == "bt2020nc" ? "bt2020" : Matrix(media);

    private static string FrameColor(RestorationMedia media)
    {
        // Raw and PNG pipes carry pixels without dependable YUV color metadata.
        var options = $"setparams=range=limited:colorspace={Matrix(media)}";
        if (media.Primaries is not ("" or "unknown" or "reserved")) options += $":color_primaries={media.Primaries}";
        if (media.Transfer is not ("" or "unknown" or "reserved")) options += $":color_trc={media.Transfer}";
        return options;
    }

    private static async Task TransferAsync(Stream source, Stream destination, CancellationToken token) =>
        await source.CopyToAsync(destination, token).ConfigureAwait(false);

    private static async Task FeedAsync(Process process, Func<Stream, CancellationToken, Task> feed, CancellationToken token)
    {
        using var stdin = process.StandardInput.BaseStream;
        await feed(stdin, token).ConfigureAwait(false);
    }

    private static async Task AwaitStagesAsync(CancellationTokenSource cancellation, params Task[] stages)
    {
        var remaining = stages.ToList();
        try
        {
            while (remaining.Count > 0)
            {
                var finished = await Task.WhenAny(remaining).ConfigureAwait(false);
                await finished.ConfigureAwait(false);
                remaining.Remove(finished);
            }
        }
        catch
        {
            cancellation.Cancel();
            try { await Task.WhenAll(stages).ConfigureAwait(false); }
            catch { /* Preserve the stage error that stopped the chain. */ }
            throw;
        }
    }

    private static async Task ChainFramesAsync(Func<Stream, CancellationToken, Task> produce,
        Func<Stream, CancellationToken, Task> consume, CancellationToken token)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        var (input, output) = await OpenFramePipeAsync(token).ConfigureAwait(false);
        using var reader = input;
        using var writer = output;
        using var close = cancel.Token.Register(() => { reader.Dispose(); writer.Dispose(); });
        async Task WriteAsync()
        {
            using (writer)
                await produce(writer, cancel.Token).ConfigureAwait(false);
        }
        var sink = consume(reader, cancel.Token);
        try { await AwaitStagesAsync(cancel, WriteAsync(), sink).ConfigureAwait(false); }
        catch when (!token.IsCancellationRequested && sink.Exception?.InnerException is HardwareEncodingException)
        {
            await sink.ConfigureAwait(false);
        }
    }

    private static async Task<(PipeStream Reader, PipeStream Writer)> OpenFramePipeAsync(CancellationToken token)
    {
        const int bufferSize = 256 * 1024;
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(token);
        NamedPipeServerStream? output = null;
        NamedPipeClientStream? input = null;
        try
        {
            var name = $"FixMyVid-frames-{Guid.NewGuid():N}";
            output = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 0, bufferSize);
            input = new NamedPipeClientStream(".", name, PipeDirection.In, PipeOptions.Asynchronous);
            await AwaitStagesAsync(connection, output.WaitForConnectionAsync(connection.Token),
                input.ConnectAsync(1500, connection.Token)).ConfigureAwait(false);
            return (input, output);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or TimeoutException)
        {
            input?.Dispose();
            output?.Dispose();
            token.ThrowIfCancellationRequested();
            // Restricted Windows processes can transfer local handles even when named-pipe access is blocked.
            var local = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.None, bufferSize);
            try { return (new AnonymousPipeClientStream(PipeDirection.In, local.ClientSafePipeHandle), local); }
            catch { local.DisposeLocalCopyOfClientHandle(); local.Dispose(); throw; }
        }
        catch
        {
            input?.Dispose();
            output?.Dispose();
            throw;
        }
    }

    public async Task<string> CompareSampleAsync(RestorationRequest request, RestorationMedia original, string sample, CancellationToken token)
    {
        if (request.SampleStart is not { } start || RestorationTools.IsAudio(request.Mode))
            throw new InvalidOperationException("Generate a picture sample first.");
        // A comparison plays as SDR even when the stand-alone result keeps HDR10.
        var (prepared, filter) = PrepareVideo(original, request.Deinterlace, request.ConvertHdr || request.PreserveHdr, fields: request.Fields);
        var restored = await InspectAsync(sample, token).ConfigureAwait(false);
        if (restored.Aspect <= 0 || Ratio(restored.Fps, '/') <= 0)
            throw new InvalidDataException("This sample does not contain a valid picture.");
        var paneHeight = Math.Max(2, (int)Math.Round(Math.Min(720, 960 / restored.Aspect) / 2) * 2);
        var paneWidth = Math.Max(2, (int)Math.Round(paneHeight * restored.Aspect / 2) * 2);
        var normalise = $"setpts=PTS-STARTPTS,fps={restored.Fps},scale={paneWidth}:{paneHeight}:flags=lanczos,setsar=1,format=yuv420p";
        var before = normalise;
        if (request.Crop is not null)
        {
            var beforeWidth = Math.Max(2, (int)Math.Round(Math.Min(paneWidth, paneHeight * prepared.Aspect) / 2) * 2);
            var beforeHeight = Math.Max(2, (int)Math.Round(Math.Min(paneHeight, paneWidth / prepared.Aspect) / 2) * 2);
            before = $"setpts=PTS-STARTPTS,fps={restored.Fps},scale={beforeWidth}:{beforeHeight}:flags=lanczos,setsar=1,format=yuv420p," +
                $"pad={paneWidth}:{paneHeight}:(ow-iw)/2:(oh-ih)/2";
        }
        var path = Path.Combine(Path.GetDirectoryName(sample)!, $"comparison-{Guid.NewGuid():N}.mp4");
        try
        {
            await RunFfmpegAsync(["-ss", Number(start), "-i", request.Source, "-i", sample, "-t", Number(restored.Duration),
                "-filter_complex", $"[0:V:0]{filter}{before}[before];[1:v:0]{(request.PreserveHdr ? HdrToSdr : "")}{normalise}[after];[before][after]hstack=shortest=1[out]",
                "-map", "[out]", "-map_chapters", "-1", ..EncodeVideo, ..ColorTags(prepared, limited: false),
                "-movflags", "+faststart", path], 0, null, null, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return path;
        }
        catch
        {
            MediaBridge.TryDelete(path);
            throw;
        }
    }
}
