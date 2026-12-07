using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace FixMyVid.Next;

internal sealed record RestorationAudio(int Position, string Label, string Language);
internal sealed record RestorationMedia(double Duration, int Width, int Height, double Aspect, string Fps,
    string FieldOrder, string Matrix, string Primaries, string Transfer, bool Hdr, bool TenBit, IReadOnlyList<RestorationAudio> Audio,
    string Range = "", bool DolbyVision = false, FieldDiagnosis Diagnosis = FieldDiagnosis.Uncertain,
    string Codec = "", bool Hdr10Plus = false);
internal sealed record RestorationRequest(string Source, RestorationMode Mode, int TargetHeight, int Track, double? SampleStart,
    int Denoise = 0, bool DoubleFps = false, DnnDevice DnnDevice = DnnDevice.Automatic,
    DeinterlaceMode Deinterlace = DeinterlaceMode.Automatic, bool ConvertHdr = false, CleanupMode Cleanup = CleanupMode.Noise,
    RestorationEncoder Encoder = RestorationEncoder.Software, RestorationCodec Codec = RestorationCodec.H264,
    bool PreserveHdr = false, FieldTreatment Fields = FieldTreatment.Automatic);
internal sealed record RestorationProgress(string Status, double? Percent = null, string? Backend = null);

internal sealed partial class RestorationEngine(string ffmpeg, string ffprobe)
{
    private static readonly string[] EncodeVideo = ["-c:v", "libx264", "-preset", "fast", "-crf", "18", "-pix_fmt", "yuv420p", "-threads:v", "4"];
    private static readonly string[] CopyTracks = ["-map", "0:a?", "-map", "0:s?", "-map", "0:t?"];
    private static string Number(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    public async Task<RestorationMedia> InspectAsync(string path, CancellationToken token)
    {
        var json = await RunAsync(ffprobe, ["-v", "error", "-show_streams", "-show_format", "-of", "json", path], token).ConfigureAwait(false);
        using var probe = JsonDocument.Parse(json);
        var streams = probe.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        var video = streams.FirstOrDefault(stream => Read(stream, "codec_type") == "video" &&
            (!stream.TryGetProperty("disposition", out var disposition) || Read(disposition, "attached_pic") != "1"));
        var width = (int)Numeric(Read(video, "width"));
        var height = (int)Numeric(Read(video, "height"));
        var sar = Ratio(Read(video, "sample_aspect_ratio"), ':');
        var fps = Read(video, "avg_frame_rate");
        if (Ratio(fps, '/') <= 0) fps = Read(video, "r_frame_rate");
        var transfer = Read(video, "color_transfer");
        var sideData = Read(video, "side_data_list");
        var dolby = sideData.Contains("DOVI", StringComparison.OrdinalIgnoreCase) ||
            sideData.Contains("Dolby Vision", StringComparison.OrdinalIgnoreCase) || Read(video, "codec_tag_string") is "dvhe" or "dvh1";
        var hdr = transfer is "smpte2084" or "arib-std-b67" || dolby || sideData.Contains("Mastering display", StringComparison.OrdinalIgnoreCase);
        var pixFmt = Read(video, "pix_fmt");
        var tenBit = Numeric(Read(video, "bits_per_raw_sample")) > 8 || new[] { "9le", "9be", "10le", "10be", "12le", "12be", "14le", "14be", "16le", "16be", "p010", "p012", "p016" }
            .Any(suffix => pixFmt.Contains(suffix, StringComparison.Ordinal));
        var audio = streams.Where(stream => Read(stream, "codec_type") == "audio").Select((stream, position) =>
        {
            stream.TryGetProperty("tags", out var tags);
            var language = Read(tags, "language");
            var title = Read(tags, "title");
            return new RestorationAudio(position, string.Join(" · ", new[] { $"#{position + 1}", language,
                Read(stream, "codec_name").ToUpperInvariant(), $"{Read(stream, "channels")} ch", title }.Where(value => value.Length > 0)), language);
        }).ToArray();
        return new RestorationMedia(Numeric(Read(probe.RootElement.GetProperty("format"), "duration")), width, height,
            height > 0 ? (double)width / height * (sar > 0 ? sar : 1) : 0, fps, Read(video, "field_order"),
            Read(video, "color_space"), Read(video, "color_primaries"), transfer, hdr, tenBit, audio, Read(video, "color_range"), dolby,
            Codec: Read(video, "codec_name"), Hdr10Plus: sideData.Contains("HDR10+", StringComparison.OrdinalIgnoreCase));
    }

    public async Task<string> RestoreAsync(RestorationRequest request, RestorationMedia media,
        IProgress<RestorationProgress> progress, CancellationToken token, RestorationMetrics? metrics = null)
    {
        var sample = request.SampleStart.HasValue;
        var start = request.SampleStart ?? 0;
        if (start < 0 || (start > 0 && start >= media.Duration))
            throw new InvalidOperationException("The sample start must be inside the video.");
        var duration = sample ? Math.Min(20, media.Duration > 0 ? media.Duration - start : 20) : media.Duration;
        var audioMode = RestorationTools.IsAudio(request.Mode);
        var combined = request.DoubleFps && !audioMode && request.Mode != RestorationMode.Rife;
        if (audioMode && (request.Track < 0 || request.Track >= media.Audio.Count))
            throw new InvalidOperationException("Select an audio track.");
        if (request.PreserveHdr && (audioMode || combined || !SupportsHdrRestoration(request.Mode) || !CanKeepHdr(media)))
            throw new InvalidOperationException("Keep HDR10 supports HDR10 sources with Lanczos or picture cleanup. Choose SDR for AI or motion interpolation.");
        var (prepared, preparation) = audioMode ? (media, "") :
            PrepareVideo(media, request.Deinterlace, request.ConvertHdr, request.PreserveHdr, request.Fields);
        var (width, height) = audioMode ? (0, 0) : GetDimensions(prepared, request.TargetHeight, request.Mode, request.PreserveHdr);
        var hdrMetadata = request.PreserveHdr ? await ReadHdrSideDataAsync(request.Source, token).ConfigureAwait(false) : null;
        if (hdrMetadata?.Dynamic == true)
            throw new InvalidOperationException("This source contains dynamic HDR metadata. Choose explicit SDR conversion or the dedicated compatibility tool.");
        if (combined) GetDimensions(prepared, request.TargetHeight, RestorationMode.Rife);
        if (request.Mode == RestorationMode.Cugan && request.Denoise is not (-1 or 0 or 3))
            throw new InvalidOperationException("Choose a supported Real-CUGAN noise level.");
        if (!audioMode && (combined || RestorationTools.NeedsComponent(request.Mode)) && (media.Width > 1920 || media.Height > 1080))
            throw new InvalidOperationException("AI video restoration accepts sources up to 1920 × 1080.");
        if (RestorationTools.IsShader(request.Mode)) await RequireFilterAsync("libplacebo", token).ConfigureAwait(false);
        if (request.Mode == RestorationMode.RnNoise) await RequireFilterAsync("arnndn", token).ConfigureAwait(false);
        var worker = combined || request.Mode == RestorationMode.Rife
            ? await FindRifeStreamAsync(progress, token).ConfigureAwait(false) : null;
        var tool = "";
        if (request.Mode == RestorationMode.Rife && worker is not null) tool = worker;
        else if (RestorationTools.NeedsComponent(request.Mode))
        {
            if (request.Mode != RestorationMode.Dnn && RestorationTools.Find(request.Mode) is null)
            {
                progress.Report(new("Downloading the local AI component…"));
                if (metrics is not null) metrics.DownloadedComponent = true;
            }
            tool = await RestorationTools.InstallAsync(request.Mode, token).ConfigureAwait(false);
        }
        var rife = "";
        if (combined && worker is not null) rife = worker;
        else if (combined)
        {
            if (RestorationTools.Find(RestorationMode.Rife) is null)
            {
                progress.Report(new("Downloading the RIFE component…"));
                if (metrics is not null) metrics.DownloadedComponent = true;
            }
            rife = await RestorationTools.InstallAsync(RestorationMode.Rife, token).ConfigureAwait(false);
        }

        var suffix = request.Mode switch
        {
            RestorationMode.AudioAi => "clean-audio",
            RestorationMode.VideoAi => $"ai-{request.TargetHeight}p",
            RestorationMode.AnimationAi => $"animation-ai-{request.TargetHeight}p",
            RestorationMode.Span => $"span-{request.TargetHeight}p",
            RestorationMode.Cugan => $"cugan-{request.TargetHeight}p",
            RestorationMode.Rife => "rife-2x-fps",
            RestorationMode.Fsrcnnx => $"fsrcnnx-{request.TargetHeight}p",
            RestorationMode.Anime4K => $"anime4k-{request.TargetHeight}p",
            RestorationMode.Dnn => $"espcn-{request.TargetHeight}p",
            RestorationMode.RnNoise => "rnnoise-audio",
            RestorationMode.Clean => "clean-picture",
            _ => $"lanczos-{request.TargetHeight}p"
        };
        if (combined) suffix += "_rife-2x-fps";
        if (!audioMode && media.Hdr) suffix += request.PreserveHdr ? "_hdr10" : "_sdr";
        if (!audioMode && (request.PreserveHdr || request.Codec == RestorationCodec.Hevc)) suffix += "_hevc";
        var directory = sample
            ? Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "FixMyVid", "Samples", Guid.NewGuid().ToString("N"))).FullName
            : Path.GetDirectoryName(request.Source)!;
        var output = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(request.Source)}_{suffix}{(sample ? "_sample" : "")}");
        var extension = sample && audioMode ? ".mka" : ".mkv";
        var partial = sample ? output + extension : Path.Combine(directory, $".fixmyvid-restoration-{Guid.NewGuid():N}{extension}");
        var scratch = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "FixMyVid", $"work-{Guid.NewGuid():N}")).FullName;
        var keepSample = false;
        try
        {
            string[] input = sample ? ["-ss", Number(start), "-i", request.Source] : ["-i", request.Source];
            string[] limit = sample ? ["-t", Number(duration)] : [];
            var outputRate = combined || request.Mode == RestorationMode.Rife ? DoubleRate(prepared.Fps) : prepared.Fps;
            if (metrics is not null)
            {
                metrics.PreparedFps = Ratio(prepared.Fps, '/');
                metrics.OutputFps = Ratio(outputRate, '/');
            }
            if (request.Mode == RestorationMode.RnNoise)
                await RestoreRnNoiseAsync(request, media, tool, input, limit, scratch, partial, sample, duration, progress, token).ConfigureAwait(false);
            else if (audioMode)
                await RestoreAudioAsync(request, media, tool, input, limit, scratch, partial, sample, progress, token).ConfigureAwait(false);
            else
            {
                var encoder = await SelectEncoderAsync(request, width, height, outputRate, progress, token).ConfigureAwait(false);
                if (hdrMetadata is not null && encoder[1] == "hevc_nvenc")
                {
                    // Probe actual metadata propagation before committing the full job to the GPU.
                    var probeFile = Path.Combine(scratch, "probe-hdr10.mkv");
                    using var probeToken = CancellationTokenSource.CreateLinkedTokenSource(token);
                    probeToken.CancelAfter(TimeSpan.FromSeconds(15));
                    try
                    {
                        await RestoreNativeVideoAsync(request, prepared, tool, input, ["-frames:v", "4"], scratch, probeFile,
                            width, height, 0, preparation, true, progress, probeToken.Token, encoder, null).ConfigureAwait(false);
                        var probeMedia = await InspectAsync(probeFile, probeToken.Token).ConfigureAwait(false);
                        await ValidateHdrRestorationAsync(probeFile, probeMedia, request.Mode, hdrMetadata, probeToken.Token).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && ex is InvalidOperationException or InvalidDataException or OperationCanceledException)
                    {
                        progress.Report(new("Switching to software encoding to retain the HDR10 metadata…"));
                        encoder = await SelectEncoderAsync(request with { Encoder = RestorationEncoder.Software },
                            width, height, outputRate, progress, token).ConfigureAwait(false);
                    }
                    finally { MediaBridge.TryDelete(probeFile); }
                }
                var targetMedia = combined ? prepared with { Fps = outputRate } : prepared;
                var needsPng = request.Mode is RestorationMode.VideoAi or RestorationMode.AnimationAi or RestorationMode.Span or RestorationMode.Cugan;
                Task RestorePicture(Stream? frames, CancellationToken jobToken)
                {
                    var sourceArgs = frames is null ? input : worker is not null && !needsPng
                        ? RifeRawInput(prepared, outputRate) : PngInput(outputRate);
                    var sizeLimit = frames is null ? limit : [];
                    var filter = frames is null ? preparation : "";
                    return request.Mode switch
                    {
                        RestorationMode.Lanczos or RestorationMode.Clean or RestorationMode.Fsrcnnx or RestorationMode.Anime4K =>
                            RestoreNativeVideoAsync(request, targetMedia, tool, sourceArgs, sizeLimit, scratch, partial, width, height,
                                duration, filter, sample, progress, jobToken, encoder, frames, metrics),
                        RestorationMode.Dnn =>
                            RestoreDnnAsync(request, targetMedia, tool, sourceArgs, sizeLimit, partial, width, height,
                                duration, filter, sample, progress, jobToken, encoder, frames, metrics),
                        _ => RestoreVideoAiAsync(request, targetMedia, tool, sourceArgs, sizeLimit, scratch, partial, width, height,
                            duration, filter, sample, progress, jobToken, encoder, frames, metrics)
                    };
                }
                if (combined)
                {
                    Task Produce(Stream stream, CancellationToken jobToken)
                    {
                        if (worker is not null)
                        {
                            Task ProduceRaw(Stream raw, CancellationToken ct) =>
                                ProduceRifeRawAsync(worker, rife, prepared, input, limit, preparation, progress, raw, ct, metrics);
                            return needsPng
                                ? ChainFramesAsync(ProduceRaw, (raw, ct) => EncodeRifePngAsync(prepared, raw, stream, ct, metrics), jobToken)
                                : ProduceRaw(stream, jobToken);
                        }
                        var stageDirectory = Directory.CreateDirectory(Path.Combine(scratch, "interpolation")).FullName;
                        return ProduceAiFramesAsync(request with { Mode = RestorationMode.Rife }, prepared, rife,
                            input, limit, stageDirectory, prepared.Width, prepared.Height, preparation, progress, jobToken, stream, metrics: metrics);
                    }
                    await ChainFramesAsync(Produce,
                        (stream, jobToken) => RestorePicture(stream, jobToken), token).ConfigureAwait(false);
                }
                else if (worker is not null)
                    await RestoreRifeStreamAsync(request, prepared, worker, tool, input, limit, preparation, partial,
                        outputRate, duration, sample, encoder, progress, token, metrics).ConfigureAwait(false);
                else await RestorePicture(null, token).ConfigureAwait(false);
            }

            progress.Report(new("Validating the output…", 99));
            var result = await InspectAsync(partial, token).ConfigureAwait(false);
            if ((!audioMode && (result.Width != width || result.Height != height || (!sample && result.Audio.Count != media.Audio.Count))) ||
                (audioMode && (result.Audio.Count != (sample ? 2 : media.Audio.Count + 1) ||
                    (!sample && (result.Width != media.Width || result.Height != media.Height)))) || result.Duration <= 0 ||
                (!audioMode && (combined || request.Mode == RestorationMode.Rife || prepared.Fps != media.Fps) &&
                    Math.Abs(Ratio(result.Fps, '/') - Ratio(outputRate, '/')) > 0.05) ||
                (!audioMode && media.Hdr && !request.PreserveHdr && (result.Hdr || result.Matrix != "bt709" || result.Transfer != "bt709")) ||
                (duration > 0 && Math.Abs(result.Duration - duration) > Math.Max(1, duration * 0.002)))
                throw new InvalidDataException("The output dimensions, duration or audio tracks could not be verified.");
            if (hdrMetadata is not null)
                await ValidateHdrRestorationAsync(partial, result, request.Mode, hdrMetadata, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (sample)
            {
                keepSample = true;
                metrics?.Complete(result.Duration);
                progress.Report(new("Sample ready", 100));
                return partial;
            }
            for (var index = 1; ; index++)
            {
                var target = (index == 1 ? output : $"{output}_{index}") + extension;
                if (File.Exists(target)) continue;
                try { File.Move(partial, target); }
                catch (IOException) when (File.Exists(target)) { continue; }
                metrics?.Complete(result.Duration);
                progress.Report(new("Ready", 100));
                return target;
            }
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
            throw;
        }
        finally
        {
            if (!keepSample) MediaBridge.TryDelete(partial);
            RestorationTools.CleanScratch(scratch);
            if (sample && !keepSample) RestorationTools.CleanScratch(directory);
        }
    }

    private async Task RequireFilterAsync(string filter, CancellationToken token)
    {
        var filters = await RunAsync(ffmpeg, ["-hide_banner", "-filters"], token).ConfigureAwait(false);
        if (!System.Text.RegularExpressions.Regex.IsMatch(filters, $@"(?m)^\s*[.TSC]+\s+{filter}\s"))
            throw new InvalidOperationException($"The configured FFmpeg build does not provide the {filter} filter.");
    }

    private async Task RestoreNativeVideoAsync(RestorationRequest request, RestorationMedia media, string shader, string[] input,
        string[] limit, string scratch, string partial, int width, int height, double duration, string preparation, bool sample,
        IProgress<RestorationProgress> progress, CancellationToken token, string[] encoder, Stream? frames, RestorationMetrics? metrics = null)
    {
        string[] device = [];
        var mode = request.Mode;
        var filter = preparation;
        var label = "Lanczos";
        if (frames is not null)
            filter += $"scale=out_color_matrix={ScaleMatrix(media)}:out_range=tv,format=yuv420p,setsar={Number(media.Aspect * media.Height / media.Width)},";
        if (RestorationTools.IsShader(mode))
        {
            File.Copy(shader, Path.Combine(scratch, "upscale.glsl"));
            device = ["-init_hw_device", "vulkan=restore", "-filter_hw_device", "restore"];
            // These shaders are trained for 2× and may skip their hook at smaller requested ratios.
            filter += "format=yuv420p,hwupload,libplacebo=w=iw*2:h=ih*2:custom_shader_path=upscale.glsl:format=yuv420p,hwdownload,format=yuv420p,";
            label = mode == RestorationMode.Fsrcnnx ? "FSRCNNX" : "Anime4K";
        }
        filter += mode == RestorationMode.Clean ? CleanupFilter(request.Cleanup) : $"scale={width}:{height}:flags=lanczos,setsar=1";
        if (request.PreserveHdr)
        {
            filter += ",format=yuv420p10le,sidedata=mode=delete:type=DYNAMIC_HDR_PLUS";
            if (mode == RestorationMode.Clean) filter += ",sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL";
        }
        if (frames is not null) filter += "," + FrameColor(media);
        string[] tracks = frames is not null ? PipeTracks(request.Source, sample) :
            ["-map", "0:V:0", ..(sample ? [] : CopyTracks), "-map_chapters", sample ? "-1" : "0"];
        await RunFfmpegAsync([..device, ..input, ..limit, ..tracks, "-c", "copy", "-vf", filter,
            ..encoder, ..ColorTags(media, limited: frames is not null || media.Range == "tv"), "-fps_mode", "passthrough", partial],
            duration, mode == RestorationMode.Clean ? "Cleaning the picture…" : $"Rescaling with {label}…", progress, token, scratch,
            frames is null ? null : (destination, ct) => TransferAsync(frames, destination, ct), metrics).ConfigureAwait(false);
    }

    private async Task RestoreRnNoiseAsync(RestorationRequest request, RestorationMedia media, string model, string[] input,
        string[] limit, string scratch, string partial, bool sample, double duration, IProgress<RestorationProgress> progress, CancellationToken token)
    {
        File.Copy(model, Path.Combine(scratch, "noise.rnnn"));
        var stream = $"0:a:{request.Track}";
        var graph = $"[{stream}]aresample=48000:async=1:first_pts=0,aformat=channel_layouts=stereo,arnndn=m=noise.rnnn:mix=0.75[clean]";
        var index = sample ? 1 : media.Audio.Count;
        string[] original = sample
            ? ["-map", stream, "-map_chapters", "-1", "-c:a:0", "pcm_s16le", "-ac:a:0", "2", "-ar:a:0", "48000",
                "-metadata:s:a:0", "title=Original (stereo comparison)"]
            : ["-map", "0:v?", ..CopyTracks, "-map_chapters", "0"];
        await RunFfmpegAsync([..input, ..limit, "-filter_complex", graph, "-c", "copy", ..original, "-map", "[clean]",
            $"-c:a:{index}", "aac", $"-b:a:{index}", "192k", $"-metadata:s:a:{index}", "title=Dialogue cleanup (RNNoise, stereo)",
            $"-metadata:s:a:{index}", $"language={media.Audio[request.Track].Language}", $"-disposition:a:{index}", "0", partial],
            duration, "Reducing audio noise with RNNoise…", progress, token, scratch).ConfigureAwait(false);
    }

    internal static (int Width, int Height) GetDimensions(RestorationMedia media, int targetHeight, RestorationMode mode = RestorationMode.Lanczos, bool preserveHdr = false)
    {
        if (media.Width <= 0 || media.Height <= 0 || media.Aspect <= 0 || ((media.Hdr || media.TenBit) && !preserveHdr))
            throw new InvalidOperationException("Video restoration currently accepts SDR video up to 8 bits per channel.");
        if (mode is RestorationMode.Rife or RestorationMode.Clean)
        {
            if (mode == RestorationMode.Clean && (media.Width % 2 != 0 || media.Height % 2 != 0))
                throw new InvalidOperationException("Keep-resolution cleanup requires even dimensions for H.264 and HEVC output.");
            if (mode == RestorationMode.Clean) return (media.Width, media.Height);
            if (Ratio(media.Fps, '/') is <= 0 or > 30 || media.Width % 2 != 0 || media.Height % 2 != 0)
                throw new InvalidOperationException("RIFE 2× needs an even-sized video with a known frame rate up to 30 FPS.");
            return (media.Width, media.Height);
        }
        if (mode == RestorationMode.Dnn && Ratio(media.Fps, '/') is <= 0 or > 120)
            throw new InvalidOperationException("DNN needs a known frame rate up to 120 FPS.");
        var maxWidth = targetHeight * 16d / 9;
        var height = Math.Min(targetHeight, maxWidth / media.Aspect);
        static int Even(double value) => Math.Max(2, (int)Math.Round(value / 2) * 2);
        var result = (Even(height * media.Aspect), Even(height));
        if (result.Item2 <= media.Height && result.Item1 <= Even(media.Height * media.Aspect))
            throw new InvalidOperationException("Choose a target larger than the current display resolution.");
        return result;
    }

    private async Task RestoreAudioAsync(RestorationRequest request, RestorationMedia media, string tool, string[] input,
        string[] limit, string scratch, string partial, bool sample, IProgress<RestorationProgress> progress, CancellationToken token)
    {
        var sourceAudio = Path.Combine(scratch, "original.wav");
        var enhancedDir = Directory.CreateDirectory(Path.Combine(scratch, "enhanced")).FullName;
        progress.Report(new("Preparing the selected audio track…"));
        await RunFfmpegAsync([..input, ..limit, "-map", $"0:a:{request.Track}", "-vn", "-af", "aresample=48000:async=1:first_pts=0",
            "-ac", "2", "-c:a", "pcm_s16le", sourceAudio], 0, null, null, token).ConfigureAwait(false);
        progress.Report(new("Reducing noise with DeepFilterNet…"));
        await RunAsync(tool, ["-D", "-a", "12", "-o", enhancedDir, sourceAudio], token).ConfigureAwait(false);
        var filtered = Directory.GetFiles(enhancedDir, "*.wav").SingleOrDefault()
            ?? throw new InvalidDataException("DeepFilterNet did not produce an audio track.");
        progress.Report(new("Saving original and restored audio…", 95));
        var trackIndex = sample ? 1 : media.Audio.Count;
        var language = media.Audio[request.Track].Language;
        string[] original = sample
            ? ["-map", "0:a", "-metadata:s:a:0", "title=Original (stereo comparison)"]
            : ["-map", "0:v?", ..CopyTracks, "-map_chapters", "0"];
        await RunFfmpegAsync(["-i", sample ? sourceAudio : request.Source, "-i", filtered, ..original, "-map", "1:a:0", "-c", "copy", $"-c:a:{trackIndex}", "aac", $"-b:a:{trackIndex}", "192k",
            $"-metadata:s:a:{trackIndex}", "title=Dialogue cleanup (AI, stereo)", $"-metadata:s:a:{trackIndex}", $"language={language}",
            $"-disposition:a:{trackIndex}", "0", partial], 0, null, null, token).ConfigureAwait(false);
    }

    private Task RestoreVideoAiAsync(RestorationRequest request, RestorationMedia media, string tool, string[] input, string[] limit,
        string scratch, string partial, int width, int height, double duration, string preparation, bool sample,
        IProgress<RestorationProgress> progress, CancellationToken token, string[] encoder, Stream? frames, RestorationMetrics? metrics)
    {
        var interpolate = request.Mode == RestorationMode.Rife;
        var rate = interpolate ? DoubleRate(media.Fps) : media.Fps;
        var sar = interpolate ? Number(media.Aspect * height / width) : "1";
        return RunFfmpegAsync([..PngInput(rate), ..PipeTracks(request.Source, sample), "-c", "copy", "-vf",
            $"scale={width}:{height}:flags=lanczos:out_color_matrix={ScaleMatrix(media)}:out_range=tv,setsar={sar},{FrameColor(media)}", ..encoder,
            ..ColorTags(media), partial], duration, $"Processing frames with {Path.GetFileNameWithoutExtension(tool)}…",
            progress, token, feed: (output, ct) => ProduceAiFramesAsync(request, media, tool, input, limit, scratch, width, height,
                preparation, progress, ct, output, frames, metrics), metrics: metrics);
    }

    private async Task ProduceAiFramesAsync(RestorationRequest request, RestorationMedia media, string tool, string[] input,
        string[] limit, string scratch, int width, int height, string preparation, IProgress<RestorationProgress> progress,
        CancellationToken token, Stream output, Stream? framesFromRife = null, RestorationMetrics? metrics = null)
    {
        var fps = Ratio(media.Fps, '/');
        if (fps <= 0 || fps > 120) throw new InvalidOperationException("Could not determine a supported frame rate for AI video restoration.");
        var from = Directory.CreateDirectory(Path.Combine(scratch, "input")).FullName;
        var to = Directory.CreateDirectory(Path.Combine(scratch, "output")).FullName;
        var interpolate = request.Mode == RestorationMode.Rife;
        var requestedScale = Math.Clamp((int)Math.Ceiling(Math.Max((double)width / media.Width, (double)height / media.Height)), 2, 4);
        var factor = request.Mode switch
        {
            RestorationMode.Span => requestedScale <= 2 ? 2 : 4,
            RestorationMode.AnimationAi or RestorationMode.Cugan => requestedScale,
            RestorationMode.Rife => 1,
            _ => 4
        };
        var batchSize = (int)Math.Clamp(320L * 1024 * 1024 / (3L * media.Width * media.Height * (interpolate ? 3 : 1 + factor * factor)), 4, 48);
        var modelRoot = Path.GetDirectoryName(tool)!;
        var commonArgs = new[] { "-i", from, "-o", to, "-j", "1:1:2" };
        string[] modelArgs = request.Mode switch
        {
            RestorationMode.Span => ["-m", Path.Combine(modelRoot, factor == 2 ? "models" : "custom_models"),
                "-n", factor == 2 ? "spanx2_ch48" : "4xNomos8k_span_otf_medium"],
            RestorationMode.Cugan => ["-m", Path.Combine(modelRoot, "models-se"), "-n", request.Denoise.ToString(CultureInfo.InvariantCulture)],
            RestorationMode.Rife => ["-m", Path.Combine(modelRoot, "rife-v4.6"), "-f", "%08d.png"],
            _ => ["-m", Path.Combine(modelRoot, "models"), "-n", request.Mode == RestorationMode.AnimationAi ? "realesr-animevideov3" : "realesrgan-x4plus"]
        };
        var toolArgs = interpolate ? [..commonArgs, ..modelArgs] : commonArgs.Concat(modelArgs)
            .Concat(["-s", factor.ToString(CultureInfo.InvariantCulture), "-t", "256", "-f", "png"]).ToArray();
        var frameFilter = $"{preparation}fps={media.Fps}:start_time=0";
        HashSet<int> cuts = [];
        if (interpolate)
        {
            progress.Report(new("Checking for hard scene cuts…"));
            cuts = await DetectSceneCutsAsync(input, limit, frameFilter, token).ConfigureAwait(false);
            progress.Report(new("Interpolating frames with RIFE…"));
        }
        using var decoder = framesFromRife is not null ? null : Start(ffmpeg, ["-v", "error", "-nostdin", ..input, ..limit,
            "-map", "0:V:0", "-vf", frameFilter, "-pix_fmt", "rgb24", "-threads:v", "2", "-f", "image2pipe",
            "-c:v", "png", "-compression_level", "1", "pipe:1"]);
        using var cancellation = token.Register(() => { if (decoder is not null) Stop(decoder); });
        var decoderErrors = decoder?.StandardError.ReadToEndAsync();
        var inputFrames = framesFromRife ?? decoder!.StandardOutput.BaseStream;
        var frames = 0;
        var profile = metrics?.Profile == true && !interpolate;
        try
        {
            var end = false;
            var carry = false;
            while (!end)
            {
                var batch = new List<string>();
                var stagingStart = Stopwatch.GetTimestamp();
                if (carry) batch.Add("frame-000.png");
                for (var index = batch.Count; index < batchSize; index++)
                {
                    var name = $"frame-{index:D3}.png";
                    using var file = File.Create(Path.Combine(from, name));
                    if (!await CopyPngAsync(inputFrames, file, token).ConfigureAwait(false))
                    {
                        end = true;
                        break;
                    }
                    batch.Add(name);
                }
                // Remove the empty EOF sentinel before passing the directory to the model.
                if (end) File.Delete(Path.Combine(from, $"frame-{batch.Count:D3}.png"));
                if (batch.Count == 0) break;
                if (profile) metrics!.PngReadWriteWall += Stopwatch.GetElapsedTime(stagingStart);
                var modelStart = Stopwatch.GetTimestamp();
                if (!interpolate || batch.Count > 1)
                    await RunAsync(tool, toolArgs, token).ConfigureAwait(false);
                if (profile)
                {
                    metrics!.ModelCliWall += Stopwatch.GetElapsedTime(modelStart);
                    var bytes = Directory.EnumerateFiles(from).Concat(Directory.EnumerateFiles(to)).Sum(path => new FileInfo(path).Length);
                    metrics.PeakBatchBytes = Math.Max(metrics.PeakBatchBytes, bytes);
                }
                var readStart = Stopwatch.GetTimestamp();
                var count = interpolate && !end ? batch.Count - 1 : batch.Count;
                for (var index = 0; index < count; index++)
                {
                    var original = Path.Combine(from, batch[index]);
                    if (interpolate)
                    {
                        // Keep the original frame and synthesize only its midpoint. Duplicate at a cut or at EOF.
                        await SendFrameAsync(original, output, token).ConfigureAwait(false);
                        var midpoint = index + 1 < batch.Count && !cuts.Contains(frames + index + 1)
                            ? Path.Combine(to, $"{2 * index + 2:D8}.png") : original;
                        await SendFrameAsync(midpoint, output, token).ConfigureAwait(false);
                    }
                    else await SendFrameAsync(Path.Combine(to, batch[index]), output, token).ConfigureAwait(false);
                    File.Delete(original);
                }
                foreach (var restored in Directory.GetFiles(to, "*.png")) File.Delete(restored);
                if (profile) metrics!.PngReadWriteWall += Stopwatch.GetElapsedTime(readStart);
                carry = interpolate && !end;
                if (carry)
                {
                    var last = Path.Combine(from, batch[^1]);
                    File.Copy(last, Path.Combine(from, "frame-000.png"));
                    File.Delete(last);
                }
                frames += count;
            }
            if (decoder is not null) await CheckExitAsync(decoder, decoderErrors!, token).ConfigureAwait(false);
            if (frames == 0) throw new InvalidDataException("No video frames were restored.");
            if (interpolate) metrics?.RecordRife(frames, cuts.Count(index => index > 0 && index < frames));
        }
        finally { if (decoder is not null) Stop(decoder); }
    }

    private async Task<HashSet<int>> DetectSceneCutsAsync(string[] input, string[] limit, string frameFilter, CancellationToken token)
    {
        var filter = frameFilter + ",select='gt(scene,0.35)',metadata=mode=print:key=lavfi.scene_score:file='pipe\\:1'";
        // Put the time limit on the input. A sparse scene detector must not scan the rest of a film for a preview.
        var output = await RunAsync(ffmpeg, ["-v", "error", ..input[..^2], ..limit, ..input[^2..],
            "-map", "0:V:0", "-vf", filter, "-an", "-f", "null", "-"], token).ConfigureAwait(false);
        return System.Text.RegularExpressions.Regex.Matches(output, @"\bpts:\s*(\d+)")
            .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToHashSet();
    }

    private static async Task SendFrameAsync(string path, Stream output, CancellationToken token)
    {
        using var frame = File.OpenRead(path);
        await frame.CopyToAsync(output, token).ConfigureAwait(false);
    }

    private static string DoubleRate(string fps)
    {
        var parts = fps.Split('/');
        return $"{2L * int.Parse(parts[0], CultureInfo.InvariantCulture)}/{parts[1]}";
    }

    private static async Task<bool> CopyPngAsync(Stream input, Stream output, CancellationToken token)
    {
        var header = new byte[8];
        if (await input.ReadAsync(header.AsMemory(0, 1), token).ConfigureAwait(false) == 0) return false;
        await input.ReadExactlyAsync(header.AsMemory(1), token).ConfigureAwait(false);
        if (!header.AsSpan().SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new InvalidDataException("FFmpeg returned an invalid PNG frame.");
        await output.WriteAsync(header, token).ConfigureAwait(false);
        var buffer = new byte[32768];
        while (true)
        {
            await input.ReadExactlyAsync(header, token).ConfigureAwait(false);
            var length = BinaryPrimitives.ReadUInt32BigEndian(header);
            if (length > 64 * 1024 * 1024) throw new InvalidDataException("Unexpected PNG chunk size.");
            await output.WriteAsync(header, token).ConfigureAwait(false);
            for (var remaining = (int)length + 4; remaining > 0;)
            {
                var count = Math.Min(remaining, buffer.Length);
                await input.ReadExactlyAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                remaining -= count;
            }
            if (header.AsSpan(4).SequenceEqual("IEND"u8)) return true;
        }
    }

    private async Task RunFfmpegAsync(string[] args, double duration, string? stage, IProgress<RestorationProgress>? progress,
        CancellationToken token, string? workingDirectory = null, Func<Stream, CancellationToken, Task>? feed = null,
        RestorationMetrics? metrics = null)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var process = Start(ffmpeg, ["-v", "error", "-nostdin", ..ProgressFrequency(metrics), "-progress", "pipe:1", "-n", ..args],
            pipeInput: feed is not null, workingDirectory: workingDirectory);
        using var cancellation = linked.Token.Register(() => Stop(process));
        var errors = process.StandardError.ReadToEndAsync();
        if (stage is not null) progress?.Report(new(stage));
        var updates = ReadFfmpegProgressAsync(process, duration, stage, progress, linked.Token, metrics: metrics);
        var exit = CheckExitAsync(process, errors, linked.Token);
        try
        {
            if (feed is null) await AwaitStagesAsync(linked, updates, exit).ConfigureAwait(false);
            else await AwaitStagesAsync(linked, exit, updates, FeedAsync(process, feed, linked.Token)).ConfigureAwait(false);
            if (metrics?.Profile == true) metrics.EncoderCpu = process.TotalProcessorTime;
        }
        catch (IOException) when (!token.IsCancellationRequested)
        {
            var detail = (await errors.ConfigureAwait(false)).Trim();
            if (detail.Length > 0) throw new InvalidOperationException(detail);
            throw;
        }
    }

    private static async Task ReadFfmpegProgressAsync(Process process, double duration, string? stage,
        IProgress<RestorationProgress>? progress, CancellationToken token, string? backend = null, RestorationMetrics? metrics = null)
    {
        while (await process.StandardOutput.ReadLineAsync(token).ConfigureAwait(false) is { } line)
        {
            if (metrics is not null && line.StartsWith("frame=", StringComparison.Ordinal) && int.TryParse(line.AsSpan(6), out var frameCount))
                metrics.ObserveFrames(frameCount);
            if (stage is not null && duration > 0 && line.StartsWith("out_time_us=", StringComparison.Ordinal) &&
                long.TryParse(line.AsSpan(12), out var microseconds))
                progress?.Report(new(stage, Math.Clamp(microseconds / (duration * 10000), 0, 97), backend));
        }
    }

    private static string[] ProgressFrequency(RestorationMetrics? metrics) => metrics is null ? [] : ["-stats_period", "0.1"];

    private static async Task<string> RunAsync(string executable, string[] args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var process = Start(executable, args);
        using var cancellation = token.Register(() => Stop(process));
        var output = process.StandardOutput.ReadToEndAsync();
        await CheckExitAsync(process, process.StandardError.ReadToEndAsync(), token).ConfigureAwait(false);
        return await output.ConfigureAwait(false);
    }

    private static Process Start(string executable, IEnumerable<string> args, bool pipeInput = false, string? workingDirectory = null)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = pipeInput };
        if (workingDirectory is not null) info.WorkingDirectory = workingDirectory;
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return Process.Start(info) ?? throw new InvalidOperationException($"Could not start {Path.GetFileName(executable)}.");
    }

    private static async Task CheckExitAsync(Process process, Task<string> errors, CancellationToken token)
    {
        await process.WaitForExitAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
        {
            var detail = (await errors.ConfigureAwait(false)).Trim();
            throw new InvalidOperationException($"Media tool failed ({process.ExitCode}). {detail}");
        }
    }

    private static void Stop(Process process)
    {
        try { if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(); } }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private static string Read(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) ? value.ToString() : "";
    private static double Numeric(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : 0;
    internal static double Ratio(string value, char delimiter)
    {
        var parts = value.Split(delimiter);
        var denominator = parts.Length == 2 ? Numeric(parts[1]) : 0;
        return denominator > 0 ? Numeric(parts[0]) / denominator : 0;
    }
}
