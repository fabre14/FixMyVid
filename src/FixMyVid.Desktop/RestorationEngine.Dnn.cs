using System.Diagnostics;
using System.IO;

namespace FixMyVid.Next;

internal enum DnnDevice { Automatic, DirectMl, OpenVino, OnnxCpu }

internal sealed partial class RestorationEngine
{
    private sealed record DnnBackend(string Label, string Options, bool RequiresDirectMl = false)
    {
        public string Filter => $"dnn_processing={Options}:input=input:output=output";

        public bool IsActive(string log) => !RequiresDirectMl ||
            (log.Contains("Using DirectML execution provider", StringComparison.Ordinal) &&
             !log.Contains("Falling back to CPU", StringComparison.Ordinal));
    }

    private static readonly DnnBackend DirectMl = new("ONNX Runtime · DirectML GPU",
        "dnn_backend=onnx:device=dml:model=espcn-onnx.onnx", true);
    private static readonly DnnBackend SecondGpu = DirectMl with { Options = DirectMl.Options + ":device_id=1" };
    private static readonly DnnBackend OpenVinoCpu = new("OpenVINO · CPU",
        "dnn_backend=openvino:device=CPU:model=espcn-openvino.onnx:layout=nchw:input_resizable=1");
    private static readonly DnnBackend OnnxCpu = new("ONNX Runtime · CPU",
        "dnn_backend=onnx:device=cpu:model=espcn-onnx.onnx");

    private static async Task<DnnBackend> SelectDnnBackendAsync(DnnDevice device, string tool, string size, string fps,
        string directory, IProgress<RestorationProgress> progress, CancellationToken token)
    {
        DnnBackend[] candidates = device switch
        {
            DnnDevice.DirectMl => [DirectMl, SecondGpu],
            DnnDevice.OpenVino => [OpenVinoCpu],
            DnnDevice.OnnxCpu => [OnnxCpu],
            _ => [DirectMl, SecondGpu, OpenVinoCpu, OnnxCpu]
        };
        var failures = new List<string>();
        foreach (var backend in candidates)
        {
            token.ThrowIfCancellationRequested();
            progress.Report(new($"Testing {backend.Label} at {size}…"));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var process = Start(tool, ["-hide_banner", "-nostdin", "-nostats", "-loglevel", "info",
                "-abort_on", "empty_output", "-f", "lavfi", "-i", $"testsrc2=s={size}:r={fps}",
                "-vf", backend.Filter, "-frames:v", "2", "-f", "null", "-"], workingDirectory: directory);
            using var cancellation = timeout.Token.Register(() => Stop(process));
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                await CheckExitAsync(process, errors, timeout.Token).ConfigureAwait(false);
                var log = await errors.ConfigureAwait(false);
                if (backend.IsActive(log)) return backend;
                failures.Add($"{backend.Label}: the graphics driver did not enable DirectML.");
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                failures.Add($"{backend.Label}: the test timed out.");
            }
            catch (InvalidOperationException)
            {
                if (process.ExitCode == unchecked((int)0xC0000135))
                    throw new InvalidOperationException("Windows could not load the ESPCN runtime DLLs. Verify the DNN component and the Microsoft Visual C++ x64 Redistributable.");
                var detail = (await errors.ConfigureAwait(false)).Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault(line => line.Contains("error", StringComparison.OrdinalIgnoreCase));
                failures.Add($"{backend.Label}: {detail?.Trim() ?? $"test failed ({process.ExitCode})"}.");
            }
        }
        throw new InvalidOperationException($"Could not start ESPCN. {string.Join(" ", failures.Distinct())}");
    }

    private async Task RestoreDnnAsync(RestorationRequest request, RestorationMedia media, string tool, string[] input,
        string[] limit, string partial, int width, int height, double duration, string deinterlace, bool sample,
        IProgress<RestorationProgress> progress, CancellationToken token, string[] encode, Stream? frames, RestorationMetrics? metrics)
    {
        // Use even input dimensions for 4:2:0 and keep the original display aspect at the final resize.
        var inputSize = $"{(media.Width + 1) & ~1}x{(media.Height + 1) & ~1}";
        var directory = Path.GetDirectoryName(tool)!;
        var backend = await SelectDnnBackendAsync(request.DnnDevice, tool, inputSize, media.Fps, directory, progress, token)
            .ConfigureAwait(false);
        var stage = $"Upscaling with ESPCN · {backend.Label}…";
        progress.Report(new(stage, 0, backend.Label));

        var scaleMatrix = ScaleMatrix(media);
        var decodeFilter = $"{deinterlace}fps={media.Fps}:start_time=0,scale=size={inputSize}:flags=bilinear:out_color_matrix={scaleMatrix}:out_range=tv,format=yuv420p";
        string[] rawOutput = ["-c:v", "rawvideo", "-pix_fmt", "yuv420p", "-threads:v", "1", "-f", "rawvideo", "pipe:1"];
        string[] RawInput(string size) =>
            ["-f", "rawvideo", "-pixel_format", "yuv420p", "-video_size", size, "-framerate", media.Fps, "-i", "pipe:0"];
        using var decoder = Start(ffmpeg, ["-v", "error", "-nostdin", ..input, ..limit, "-map", "0:V:0", "-vf", decodeFilter, ..rawOutput],
            pipeInput: frames is not null);
        using var pipeline = CancellationTokenSource.CreateLinkedTokenSource(token);
        Process? inference = null;
        Process? encoder = null;
        try
        {
            inference = Start(tool, ["-hide_banner", "-nostdin", "-nostats", "-loglevel", "info",
                "-abort_on", "empty_output", ..RawInput(inputSize), "-vf",
                $"{backend.Filter},scale={width}:{height}:flags=lanczos", ..rawOutput], pipeInput: true, workingDirectory: directory);
            encoder = Start(ffmpeg, ["-v", "error", "-nostdin", ..ProgressFrequency(metrics), "-progress", "pipe:1", "-n", ..RawInput($"{width}x{height}"),
                ..PipeTracks(request.Source, sample), "-c", "copy", "-vf", $"setsar=1,{FrameColor(media)}",
                ..encode, ..ColorTags(media), partial], pipeInput: true);
            using var cancellation = pipeline.Token.Register(() => { Stop(encoder); Stop(inference); Stop(decoder); });
            var decoderErrors = decoder.StandardError.ReadToEndAsync();
            var inferenceLog = inference.StandardError.ReadToEndAsync();
            var encoderErrors = encoder.StandardError.ReadToEndAsync();
            var pending = new List<Task>
            {
                RelayFramesAsync(decoder, inference, pipeline.Token),
                RelayFramesAsync(inference, encoder, pipeline.Token),
                ReadFfmpegProgressAsync(encoder, duration, stage, progress, pipeline.Token, backend.Label, metrics),
                CheckExitAsync(decoder, decoderErrors, pipeline.Token),
                CheckExitAsync(inference, inferenceLog, pipeline.Token),
                CheckExitAsync(encoder, encoderErrors, pipeline.Token)
            };
            if (frames is not null)
                pending.Add(FeedAsync(decoder, (destination, ct) => TransferAsync(frames, destination, ct), pipeline.Token));
            try
            {
                await AwaitStagesAsync(pipeline, pending.ToArray()).ConfigureAwait(false);
                if (metrics?.Profile == true) metrics.EncoderCpu = encoder.TotalProcessorTime;
            }
            catch (Exception ex)
            {
                token.ThrowIfCancellationRequested();
                var errors = new[] { await decoderErrors, await inferenceLog, await encoderErrors };
                if (IsHardwareEncodeFailure(encode, errors[2]))
                    throw new HardwareEncodingException(errors[2].Trim(), ex);
                var detail = string.Join("\n", errors.SelectMany(log => log.Split('\n'))
                    .Where(line => line.Contains("error", StringComparison.OrdinalIgnoreCase)).Take(5));
                if (detail.Length > 0) throw new InvalidOperationException($"ESPCN processing failed. {detail.Trim()}");
                throw;
            }
            if (!backend.IsActive(await inferenceLog.ConfigureAwait(false)))
                throw new InvalidOperationException("DirectML became unavailable during processing. Select a CPU backend to retry.");
        }
        finally
        {
            if (encoder is not null) { Stop(encoder); encoder.Dispose(); }
            if (inference is not null) { Stop(inference); inference.Dispose(); }
            Stop(decoder);
        }
    }

    private static async Task RelayFramesAsync(Process from, Process to, CancellationToken token)
    {
        // Close stdin at EOF so the downstream process flushes its last frames.
        using var destination = to.StandardInput.BaseStream;
        await from.StandardOutput.BaseStream.CopyToAsync(destination, token).ConfigureAwait(false);
    }
}
