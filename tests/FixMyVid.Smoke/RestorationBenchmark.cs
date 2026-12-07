using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using FixMyVid.Next;

internal static partial class Program
{
    private static async Task RestorationBenchmarkAsync()
    {
        if (RestorationTools.FindRifeStream() is null)
            throw new InvalidOperationException("Stage the native RIFE process before running this benchmark.");
        var source = Path.Combine(work, "Widescreen motion and texture.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=720x304:r=24:d=12",
            "-vf", "noise=alls=6:allf=t+u:all_seed=2048", "-c:v", "libx264", "-threads:v", "4", "-crf", "18", source);
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var media = await engine.InspectAsync(source, CancellationToken.None);
        var results = new List<object>();
        foreach (var mode in new[] { RestorationMode.Span, RestorationMode.Cugan, RestorationMode.Cugan, RestorationMode.Span })
        {
            if (RestorationTools.Find(mode) is null)
                throw new InvalidOperationException($"Install the optional {mode} component before timing it.");
            var metrics = new RestorationMetrics(profile: true);
            var streamed = false;
            var output = await engine.RestoreAsync(new(source, mode, 720, 0, null, DoubleFps: true),
                media, new InlineProgress(value => { streamed |= value.Backend == "RIFE · streaming"; }), CancellationToken.None, metrics);
            var count = await Run(ffprobe, "-v", "error", "-count_frames", "-select_streams", "v:0", "-show_entries",
                "stream=nb_read_frames", "-of", "csv=p=0", output);
            var frames = int.Parse(count.Trim(), CultureInfo.InvariantCulture);
            Check(streamed && frames == 576 && frames == metrics.OutputFrames && metrics.PeakBatchBytes > 0,
                $"{mode} streams RIFE and keeps the exact 576-frame output");
            results.Add(new
            {
                Mode = mode.ToString(), TotalSeconds = metrics.Total.TotalSeconds,
                ToFirstEncodedFrameSeconds = metrics.Startup.TotalSeconds, PngAdapterCpuSeconds = metrics.PngEncodeCpu.TotalSeconds,
                PngTransfersElapsedSeconds = metrics.PngReadWriteWall.TotalSeconds,
                ModelCliIncludingImageIoSeconds = metrics.ModelCliWall.TotalSeconds,
                FinalEncoderIncludingDecodeAndScaleCpuSeconds = metrics.EncoderCpu.TotalSeconds,
                metrics.PeakBatchBytes, Frames = frames
            });
        }

        // A separate control provides decode and encode costs. The baseline uses the same scene,
        // dimensions and cadence, with classic resizing in place of neural detail reconstruction.
        var pngControl = Path.Combine(work, "png-control.nut");
        await Run(ffmpeg, "-v", "error", "-i", source, "-vf", "fps=48,scale=1440:608:flags=lanczos",
            "-pix_fmt", "rgb24", "-threads:v", "2", "-c:v", "png", "-compression_level", "1", pngControl);
        var (decode, encode) = await MeasureCodecControlAsync(pngControl);
        File.Delete(pngControl);
        var report = new
        {
            Input = "12 s of 720×304 at 24 FPS with deterministic motion and noise, seed 2048",
            Output = "1280×540 at 48 FPS, both models use 2×, x264 fast / CRF 18",
            Results = results,
            Controls = new { PngDecodeAndResizeCpuSeconds = decode.TotalSeconds, X264CpuSeconds = encode.TotalSeconds },
            Notes = "Model CLI elapsed includes reading and writing PNG. Transfer elapsed can include waiting on another stage. CPU and elapsed stage times overlap and must not be summed. Peak refers to the combined input and output on-disk PNG batch."
        };
        var reportPath = Path.Combine(work, "restoration-benchmark.json");
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(reportPath, json);
        Console.WriteLine(json);
        Console.WriteLine($"Benchmark saved at {reportPath}");
    }

    private static async Task<(TimeSpan Decode, TimeSpan Encode)> MeasureCodecControlAsync(string pngControl)
    {
        Process StartControl(bool reader, params string[] args)
        {
            var start = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardOutput = reader, RedirectStandardInput = !reader };
            foreach (var arg in new[] { "-v", "error", "-nostdin" }.Concat(args))
                start.ArgumentList.Add(arg);
            return Process.Start(start)!;
        }

        using var decoder = StartControl(true, "-threads", "2", "-i", pngControl, "-vf", "scale=1280:540:flags=lanczos,format=yuv420p",
            "-c:v", "rawvideo", "-threads:v", "1", "-f", "rawvideo", "pipe:1");
        using var encoder = StartControl(false, "-f", "rawvideo", "-pixel_format", "yuv420p", "-video_size", "1280x540",
            "-framerate", "48", "-i", "pipe:0", "-c:v", "libx264", "-preset", "fast", "-crf", "18", "-threads:v", "4", "-f", "null", "-");
        var decoderErrors = decoder.StandardError.ReadToEndAsync();
        var encoderErrors = encoder.StandardError.ReadToEndAsync();
        try
        {
            using (var destination = encoder.StandardInput.BaseStream)
                await decoder.StandardOutput.BaseStream.CopyToAsync(destination);
            await Task.WhenAll(decoder.WaitForExitAsync(), encoder.WaitForExitAsync());
            if (decoder.ExitCode != 0 || encoder.ExitCode != 0)
                throw new InvalidOperationException((await decoderErrors) + (await encoderErrors));
            return (decoder.TotalProcessorTime, encoder.TotalProcessorTime);
        }
        finally
        {
            if (!decoder.HasExited) decoder.Kill();
            if (!encoder.HasExited) encoder.Kill();
        }
    }
}
