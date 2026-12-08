using System.IO;
using System.Text.Json;
using FixMyVid.Next;

internal static partial class Program
{
    private static void SegmentSelectionWorkflow()
    {
        var editor = new SegmentEditor("cuts.mkv", []);
        editor.SetSegments([new(1, 0, 2, false, "First"), new(2, 2, 4, false, "Second")]);
        editor.UpdateMarkedSegments("All");
        Check(editor.Selection.Length == 2, "All selects both segments");
        editor.UpdateMarkedSegments("None");
        Check(editor.Selection.Length == 0, "None clears the segment selection");
        editor.UpdateMarkedSegments("Invert");
        Check(editor.Selection is [_, { Index: 2 }], "Invert selects the two cleared rows in order");
    }

    private static async Task SceneAndHardwareWorkflow()
    {
        Check(new HardwareProfile(null, null).RecommendConcurrency(1920, 1080, true) == 1 &&
            new HardwareProfile(32768, 2048).RecommendConcurrency(3840, 2160, true) == 1,
            "Memory policy recommends one job when capacity is unknown or constrained");
        var profile = new HardwareProfile(32768, 16384);
        Check(profile.RecommendConcurrency(1920, 1080, true) == 4 &&
            profile.RecommendConcurrency(3840, 2160, true) == 1,
            "Memory policy reduces recommended concurrency as resolution increases");
        var actual = await HardwareProfile.ReadAsync();
        Check(actual.FreeRamMiB is null or >= 0 && actual.FreeVramMiB is null or >= 0,
            "Hardware discovery returns available memory or an explicit unavailable value");
        var folder = Directory.CreateDirectory(Path.Combine(work, "scenes")).FullName;
        var source = Path.Combine(folder, "cuts.mkv");
        try
        {
            await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "color=black:s=160x90:r=12:d=2",
                "-f", "lavfi", "-i", "color=white:s=160x90:r=12:d=2",
                "-f", "lavfi", "-i", "sine=d=4", "-filter_complex", "[0:v][1:v]concat=n=2:v=1:a=0[v]",
                "-map", "[v]", "-map", "2:a", "-c:v", "libx264", "-force_key_frames", "2", "-c:a", "flac", source);
            var original = File.ReadAllBytes(source);
            var engine = new RestorationEngine(ffmpeg, ffprobe);
            var scenes = await engine.DetectScenesAsync(source, CancellationToken.None);
            Check(scenes is [var cut] && Math.Abs(cut - 2) < 0.1, "Scene detector locates the synthetic cut at two seconds");
            var (output, count) = await engine.WriteSceneChaptersAsync(source, CancellationToken.None);
            Check(output is not null && count == 2, "Scene command writes a separate copy with two chapters");
            using var probe = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-show_chapters", "-show_streams", "-of", "json", output!));
            var chapters = probe.RootElement.GetProperty("chapters");
            Check(chapters.GetArrayLength() == 2 && chapters[1].GetProperty("start_time").GetString() == "2.000000" &&
                probe.RootElement.GetProperty("streams").EnumerateArray().Any(stream => stream.GetProperty("codec_name").GetString() == "flac"),
                "Chapter output preserves the audio codec and uses the detected timestamp");
            var fromScenes = await engine.AnalyzeSegmentsAsync(source, false, CancellationToken.None);
            var fromChapters = await engine.AnalyzeSegmentsAsync(output!, false, CancellationToken.None);
            Check(fromScenes.Length == 2 && !fromScenes[0].Chapter && fromChapters.Length == 2 &&
                fromChapters.All(segment => segment.Chapter) && fromChapters[1].Start == 2,
                "The selector prefers chapter metadata and falls back to ordered scene ranges");
            var clip = await engine.ExportSegmentAsync(source, fromScenes[1], folder, CancellationToken.None);
            var clipInfo = await engine.InspectAsync(clip, CancellationToken.None);
            Check(Path.GetFileName(clip) == "cuts_escena_02.mkv" && Math.Abs(clipInfo.Duration - 2) < 0.15,
                $"Export creates a playable named clip from the selected segment ({clipInfo.Duration:0.000}s, {fromScenes[1].Start:0.000}s, {Path.GetFileName(clip)})");
            Check((await engine.AnalyzeSegmentsAsync(clip, false, CancellationToken.None)).Length == 0,
                "A clip with no cuts or chapters produces an empty segment list");
            var queued = await QueuedMediaJobs.RunAsync(script, new QueueRecipe(JobKind.Segment, source, folder,
                "samsung_tizen_qled", false, Segment: fromScenes[0]), new Progress<RestorationProgress>(), CancellationToken.None);
            Check(File.Exists(queued) && queued.EndsWith("_escena_01.mkv"), "The production queue runner exports an independent segment");
            Check(File.ReadAllBytes(source).SequenceEqual(original), "Scene chapter generation preserves the original bytes");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
            Directory.Delete(folder);
        }
    }
}
