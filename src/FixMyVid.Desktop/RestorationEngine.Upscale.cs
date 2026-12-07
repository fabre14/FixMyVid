using System.Globalization;
using System.IO;

namespace FixMyVid.Next;

internal sealed partial class RestorationEngine
{
    private sealed record NativeUpscaler(string Executable, string Model, int Scale, string Name, string? WorkerArgument);

    private static bool SupportsNativeUpscaler(RestorationMode mode) =>
        mode is RestorationMode.Span or RestorationMode.Cugan or RestorationMode.VideoAi or RestorationMode.AnimationAi;

    private static string EsrganModelName(RestorationMode mode) =>
        mode == RestorationMode.AnimationAi ? "realesr-animevideov3" : "realesrgan-x4plus";

    private static int UpscaleFactor(RestorationMedia media, int width, int height) =>
        Math.Clamp((int)Math.Ceiling(Math.Max((double)width / media.Width, (double)height / media.Height)), 2, 4);

    private static int SpanScale(int factor) => factor == 2 ? 2 : 4;

    private static string SpanModel(string tool, int scale) =>
        Path.Combine(Path.GetDirectoryName(tool)!, scale == 2 ? "models" : "custom_models",
            scale == 2 ? "spanx2_ch48" : "4xNomos8k_span_otf_medium");

    private static string CuganModel(string tool, int scale, int denoise)
    {
        var variant = denoise switch { -1 => "conservative", 0 => "no-denoise", _ => "denoise3x" };
        return Path.Combine(Path.GetDirectoryName(tool)!, "models-se", $"up{scale}x-{variant}");
    }

    private async Task<NativeUpscaler?> ProbeUpscalerAsync(RestorationRequest request, RestorationMedia media,
        string tool, int width, int height, CancellationToken token)
    {
        var executable = (locateUpscaler ?? RestorationTools.FindUpscaleStream)();
        if (executable is null) return null;
        var factor = UpscaleFactor(media, width, height);
        var (model, scale, name, probe, argument) = request.Mode switch
        {
            RestorationMode.Cugan => (CuganModel(tool, factor, request.Denoise), factor, "Real-CUGAN", "--probe-cugan",
                request.Denoise.ToString(CultureInfo.InvariantCulture)),
            RestorationMode.VideoAi => (Path.Combine(Path.GetDirectoryName(tool)!, "models", EsrganModelName(request.Mode)),
                4, "Real-ESRGAN", "--probe-esrgan", "esrgan"),
            RestorationMode.AnimationAi => (Path.Combine(Path.GetDirectoryName(tool)!, "models", $"{EsrganModelName(request.Mode)}-x{factor}"),
                factor, "Real-ESRGAN", "--probe-esrgan", "esrgan"),
            _ => (SpanModel(tool, SpanScale(factor)), SpanScale(factor), "SPAN", "--probe", (string?)null)
        };
        if (!File.Exists(model + ".param") || !File.Exists(model + ".bin")) return null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            await RunAsync(executable, [probe], limit.Token).ConfigureAwait(false);
            return new(executable, model, scale, name, argument);
        }
        catch (InvalidOperationException) { token.ThrowIfCancellationRequested(); }
        catch (System.ComponentModel.Win32Exception) { token.ThrowIfCancellationRequested(); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        return null;
    }

    private Task RestoreUpscalerAsync(RestorationRequest request, RestorationMedia media, NativeUpscaler upscaler,
        string[] input, string[] limit, string partial, int width, int height, double duration, string preparation, bool sample,
        string[] encoder, IProgress<RestorationProgress> progress, CancellationToken token, Stream? frames, RestorationMetrics? metrics)
    {
        var scaled = media with { Width = media.Width * upscaler.Scale, Height = media.Height * upscaler.Scale };
        progress.Report(new($"Upscaling with {upscaler.Name}…", Backend: $"{upscaler.Name} · streaming"));
        return RunFfmpegAsync([..RifeRawInput(scaled, media.Fps), ..PipeTracks(request.Source, sample), "-c", "copy", "-vf",
            $"scale={width}:{height}:flags=lanczos:out_color_matrix={ScaleMatrix(media)}:out_range=tv,setsar=1,{FrameColor(media)}",
            ..encoder, ..ColorTags(media), partial], duration, $"Encoding {upscaler.Name} frames…", progress, token,
            feed: (output, ct) => ProduceUpscaleAsync(upscaler, media, input, limit, preparation, frames, output, ct, metrics),
            metrics: metrics);
    }

    private async Task ProduceUpscaleAsync(NativeUpscaler upscaler, RestorationMedia media, string[] input,
        string[] limit, string preparation, Stream? frames, Stream output, CancellationToken token, RestorationMetrics? metrics)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        string[] arguments = [media.Width.ToString(CultureInfo.InvariantCulture), media.Height.ToString(CultureInfo.InvariantCulture),
            upscaler.Scale.ToString(CultureInfo.InvariantCulture), upscaler.Model];
        if (upscaler.WorkerArgument is { } argument)
            arguments = [..arguments, argument];
        using var worker = Start(upscaler.Executable, arguments, pipeInput: true, profileNative: metrics?.Profiler is not null);
        using var stopWorker = linked.Token.Register(() => Stop(worker));
        using var decoder = frames is not null ? null : Start(ffmpeg, [..RestorationMetrics.FfmpegLog(metrics), "-nostdin", ..input, ..limit,
            "-map", "0:V:0", "-vf", $"{preparation}fps={media.Fps}:start_time=0",
            "-pix_fmt", "bgr24", "-threads:v", "1", "-f", "rawvideo", "pipe:1"]);
        using var stopDecoder = decoder is null ? default : linked.Token.Register(() => Stop(decoder));
        var inputStream = frames ?? decoder!.StandardOutput.BaseStream;
        await AwaitStagesAsync(linked,
            CheckExitAsync(worker, RestorationMetrics.Watch(worker, metrics, "Upscaler worker"), linked.Token),
            decoder is null ? Task.CompletedTask : CheckExitAsync(decoder, RestorationMetrics.Watch(decoder, metrics, "Source decoder", ffmpeg: true), linked.Token),
            FeedAsync(worker, (destination, ct) => TransferAsync(inputStream, destination, ct), linked.Token),
            TransferAsync(worker.StandardOutput.BaseStream, output, linked.Token)).ConfigureAwait(false);
    }
}
