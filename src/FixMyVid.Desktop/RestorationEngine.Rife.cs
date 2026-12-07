using System.Globalization;
using System.IO;

namespace FixMyVid.Next;

internal sealed partial class RestorationEngine
{
    private static string[] RifeRawInput(RestorationMedia media, string fps) =>
        ["-f", "rawvideo", "-pixel_format", "bgr24", "-video_size", $"{media.Width}x{media.Height}", "-framerate", fps, "-i", "pipe:0"];

    private async Task<string?> FindRifeStreamAsync(IProgress<RestorationProgress> progress, CancellationToken token)
    {
        var executable = RestorationTools.FindRifeStream();
        if (executable is null) return null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            await RunAsync(executable, ["--probe"], limit.Token).ConfigureAwait(false);
            return executable;
        }
        catch (InvalidOperationException) { token.ThrowIfCancellationRequested(); }
        catch (System.ComponentModel.Win32Exception) { token.ThrowIfCancellationRequested(); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        progress.Report(new("The RIFE streaming process is unavailable. Using the local RIFE image batches…"));
        return null;
    }

    private async Task ProduceRifeRawAsync(string worker, string tool, RestorationMedia media, string[] input, string[] limit,
        string preparation, IProgress<RestorationProgress> progress, Stream output, CancellationToken token, RestorationMetrics? metrics)
    {
        var frameFilter = $"{preparation}fps={media.Fps}:start_time=0";
        progress.Report(new("Checking for hard scene cuts…"));
        var cuts = await DetectSceneCutsAsync(input, limit, frameFilter, token, metrics).ConfigureAwait(false);
        progress.Report(new("Interpolating frames with RIFE…", Backend: "RIFE · streaming"));

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var decoder = Start(ffmpeg, [..RestorationMetrics.FfmpegLog(metrics), "-nostdin", ..input, ..limit, "-map", "0:V:0", "-vf", frameFilter,
            "-pix_fmt", "bgr24", "-threads:v", "1", "-f", "rawvideo", "pipe:1"]);
        using var stopDecoder = linked.Token.Register(() => Stop(decoder));
        using var model = Start(worker, [media.Width.ToString(CultureInfo.InvariantCulture), media.Height.ToString(CultureInfo.InvariantCulture),
            "rife-v4.6"], pipeInput: true, workingDirectory: Path.GetDirectoryName(tool)!, profileNative: metrics?.Profiler is not null);
        using var stopModel = linked.Token.Register(() => Stop(model));
        var decoderError = RestorationMetrics.Watch(decoder, metrics, "Source decoder", ffmpeg: true);
        var modelError = RestorationMetrics.Watch(model, metrics, "RIFE worker");
        async Task FeedModel(Stream target, CancellationToken ct)
        {
            var source = decoder.StandardOutput.BaseStream;
            var record = new byte[1 + checked(media.Width * media.Height * 3)];
            var index = 0;
            var repeats = 0;
            for (; ; index++)
            {
                var count = await source.ReadAtLeastAsync(record.AsMemory(1), record.Length - 1, false, ct)
                    .ConfigureAwait(false);
                if (count == 0) break;
                if (count != record.Length - 1) throw new InvalidDataException("FFmpeg returned an incomplete RIFE frame.");
                record[0] = index > 0 && cuts.Contains(index) ? (byte)1 : (byte)0;
                repeats += record[0];
                if (metrics is not null) metrics.ObserveRifeMotion(record.AsSpan(1));
                await target.WriteAsync(record, ct).ConfigureAwait(false);
            }
            metrics?.RecordRife(index, repeats);
        }
        try
        {
            await AwaitStagesAsync(linked,
                CheckExitAsync(model, modelError, linked.Token), CheckExitAsync(decoder, decoderError, linked.Token),
                FeedAsync(model, FeedModel, linked.Token), TransferAsync(model.StandardOutput.BaseStream, output, linked.Token))
                .ConfigureAwait(false);
        }
        catch (IOException) when (!token.IsCancellationRequested)
        {
            var detail = (await modelError.ConfigureAwait(false)).Trim();
            if (detail.Length > 0) throw new InvalidOperationException(detail);
            throw;
        }
    }

    private async Task EncodeRifePngAsync(RestorationMedia media, Stream raw, Stream output, CancellationToken token, RestorationMetrics? metrics)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var ff = Start(ffmpeg, [..RestorationMetrics.FfmpegLog(metrics), "-nostdin", ..RifeRawInput(media, DoubleRate(media.Fps)),
            "-c:v", "png", "-pix_fmt", "rgb24", "-threads:v", "2", "-compression_level", "1", "-f", "image2pipe", "pipe:1"],
            pipeInput: true);
        using var stop = linked.Token.Register(() => Stop(ff));
        await AwaitStagesAsync(linked, CheckExitAsync(ff, RestorationMetrics.Watch(ff, metrics, "PNG adapter", ffmpeg: true), linked.Token),
            FeedAsync(ff, (destination, ct) => TransferAsync(raw, destination, ct), linked.Token),
            TransferAsync(ff.StandardOutput.BaseStream, output, linked.Token)).ConfigureAwait(false);
        if (metrics?.Profile == true) metrics.PngEncodeCpu = ff.TotalProcessorTime;
    }

    private Task RestoreRifeStreamAsync(RestorationRequest request, RestorationMedia media, string worker, string tool,
        string[] input, string[] limit, string preparation, string partial, string rate, double duration, bool sample,
        string[] encoder, IProgress<RestorationProgress> progress, CancellationToken token, RestorationMetrics? metrics)
    {
        var sar = Number(media.Aspect * media.Height / media.Width);
        return RunFfmpegAsync([..RifeRawInput(media, rate), ..PipeTracks(request.Source, sample), "-c", "copy", "-vf",
            $"scale=out_color_matrix={ScaleMatrix(media)}:out_range=tv,setsar={sar},{FrameColor(media)}",
            ..encoder, ..ColorTags(media), partial], duration, "Encoding RIFE frames…", progress, token,
            feed: (output, ct) => ProduceRifeRawAsync(worker, tool, media, input, limit, preparation, progress, output, ct, metrics),
            metrics: metrics);
    }
}
