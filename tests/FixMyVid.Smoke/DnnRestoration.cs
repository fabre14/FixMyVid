using System.Diagnostics;
using System.IO;
using FixMyVid.Next;

internal static partial class Program
{
    private sealed class InlineProgress(Action<RestorationProgress> report) : IProgress<RestorationProgress>
    {
        public void Report(RestorationProgress value) => report(value);
    }

    private static async Task DnnRestorationWorkflow()
    {
        if (RestorationTools.Find(RestorationMode.Dnn) is null)
        {
            Console.WriteLine("SKIP: optional FFmpeg DNN component is not installed");
            return;
        }
        var folder = Directory.CreateDirectory(Path.Combine(work, "dnn")).FullName;
        var source = Path.Combine(folder, "SD con subtítulos.mkv");
        var captions = Path.Combine(folder, "subtitles.srt");
        await File.WriteAllTextAsync(captions, "1\n00:00:00,250 --> 00:00:02,000\nESPCN test\n");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=720x304:r=24:d=3",
            "-f", "lavfi", "-i", "sine=f=440:d=3", "-i", captions,
            "-map", "0:v", "-map", "1:a", "-map", "2:s", "-c:v", "mpeg4", "-c:a", "ac3", "-c:s", "srt",
            "-colorspace", "smpte170m", "-metadata:s:s:0", "language=spa", source);
        var originalBefore = await File.ReadAllBytesAsync(source);
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var media = await engine.InspectAsync(source, CancellationToken.None);
        foreach (var (device, sample, expectedBackend) in new (DnnDevice, double?, string?)[]
        {
            (DnnDevice.Automatic, null, null),
            (DnnDevice.OpenVino, 0.5, "OpenVINO · CPU"),
            (DnnDevice.OnnxCpu, 0.5, "ONNX Runtime · CPU")
        })
        {
            string? backend = null;
            var timer = Stopwatch.StartNew();
            var output = await engine.RestoreAsync(new(source, RestorationMode.Dnn, 1080, 0, sample, DnnDevice: device),
                media, new InlineProgress(value => backend = value.Backend ?? backend), CancellationToken.None);
            var result = await engine.InspectAsync(output, CancellationToken.None);
            Check(backend is not null && (expectedBackend is null || backend == expectedBackend),
                $"ESPCN {device} reports {backend} in {timer.Elapsed.TotalSeconds:F2} s");
            Check(result is { Width: 1920, Height: 810, Fps: "24/1", Matrix: "smpte170m" } &&
                result.Audio.Count == (sample.HasValue ? 0 : 1), "ESPCN keeps the widescreen aspect, frame rate and color matrix");
            if (sample.HasValue) continue;

            var tracks = await Run(ffprobe, "-v", "error", "-show_entries", "stream=codec_name:stream_tags=language", "-of", "csv=p=0", output);
            Check(tracks.Contains("ac3") && tracks.Contains("subrip,spa"), "The full ESPCN output preserves the AC-3 track and Spanish subtitles");
            var originalSubtitle = await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0:s:0", "-f", "srt", "-");
            var restoredSubtitle = await Run(ffmpeg, "-v", "error", "-i", output, "-map", "0:s:0", "-f", "srt", "-");
            Check(restoredSubtitle == originalSubtitle, "ESPCN preserves subtitle content and timestamps");
        }

        Check(originalBefore.SequenceEqual(await File.ReadAllBytesAsync(source)), "ESPCN leaves the input video intact");
        using var cancel = new CancellationTokenSource();
        try
        {
            await engine.RestoreAsync(new(source, RestorationMode.Dnn, 1080, 0, null), media,
                new InlineProgress(value => { if (value.Backend?.Contains("DirectML") == true || value.Status.StartsWith("Upscaling with ESPCN")) cancel.Cancel(); }), cancel.Token);
            throw new Exception("FAIL: the ESPCN job did not stop on cancellation");
        }
        catch (OperationCanceledException)
        {
            Check(!Directory.EnumerateFiles(folder, ".fixmyvid-restoration-*").Any(), "Cancelling ESPCN removes the partial output");
        }
    }
}
