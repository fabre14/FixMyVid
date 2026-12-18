using System.IO;
using System.Text.Json;
using FixMyVid.Next;

internal static partial class Program
{
    private static void SegmentSelectionWorkflow()
    {
        var editor = new SegmentEditor("cuts.mkv", []);
        editor.SetDuration(4);
        var start = (System.Windows.Controls.Slider)editor.FindName("InSlider");
        var end = (System.Windows.Controls.TextBox)editor.FindName("OutTime");
        start.Value = 1.25;
        end.Text = "00:00:02.500";
        Check(editor.ExportSelection is [{ Manual: true, Start: 1.25, End: 2.5 }] &&
            ((System.Windows.Controls.TextBox)editor.FindName("InTime")).Text == "00:00:01.250" &&
            ((System.Windows.Controls.Slider)editor.FindName("OutSlider")).Value == 2.5,
            "Manual Split synchronizes the timeline and millisecond time fields");
        end.Text = "00:00:01.000";
        Check(editor.ExportSelection.Length == 0, "Manual Split rejects a reversed range");
        ((System.Windows.Controls.RadioButton)editor.FindName("SceneMode")).IsChecked = true;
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
        var scratch = Path.Combine(work, "scratch-cleanup");
        var abandoned = Directory.CreateDirectory(Path.Combine(scratch, $"work-{Guid.NewGuid():N}")).FullName;
        var active = Directory.CreateDirectory(Path.Combine(scratch, $"work-{Guid.NewGuid():N}")).FullName;
        var unmanaged = Directory.CreateDirectory(Path.Combine(scratch, $"work-{Guid.NewGuid():N}")).FullName;
        using (RestorationScratch.OpenLease(abandoned)) { }
        using (RestorationScratch.OpenLease(active))
        {
            Check(RestorationScratch.CleanOld(scratch, DateTime.UtcNow.AddDays(3)) == 1 &&
                !Directory.Exists(abandoned) && Directory.Exists(active) && Directory.Exists(unmanaged),
                "Work cleanup removes only expired abandoned work and skips active and unmanaged folders");
        }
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
            var black = await engine.ReadSplitFrameAsync(source, 0.5, CancellationToken.None);
            var white = await engine.ReadSplitFrameAsync(source, 2.5, CancellationToken.None);
            Check(black.Length > 24 && white.Length > 24 &&
                black.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
                !black.SequenceEqual(white) && Directory.GetFiles(folder).Length == 1 &&
                File.ReadAllBytes(source).SequenceEqual(original), "Split returns distinct reference PNGs in memory and preserves the source");
            Check((await engine.ReadSplitFrameAsync(source, 8, CancellationToken.None)).Length == 0,
                "Split preview can return no frame beyond the end of the video");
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
            var index = await engine.ReadKeyframesAsync(source, CancellationToken.None);
            var clip = await engine.ExportSegmentAsync(source, fromScenes[1], folder, CancellationToken.None);
            Check(ReferenceEquals(index, await engine.ReadKeyframesAsync(source, CancellationToken.None)),
                "Repeated cuts on one revision reuse the keyframe index");
            File.SetLastWriteTimeUtc(source, File.GetLastWriteTimeUtc(source).AddMinutes(-1));
            Check(!ReferenceEquals(index, await engine.ReadKeyframesAsync(source, CancellationToken.None)),
                "Changing the source revision discards the previous keyframe index");
            var clipInfo = await engine.InspectAsync(clip, CancellationToken.None);
            Check(Path.GetFileName(clip) == "cuts_escena_02.mkv" && Math.Abs(clipInfo.Duration - 2) < 0.15,
                $"Export creates a playable named clip from the selected segment ({clipInfo.Duration:0.000}s, {fromScenes[1].Start:0.000}s, {Path.GetFileName(clip)})");
            Check((await engine.AnalyzeSegmentsAsync(clip, false, CancellationToken.None)).Length == 0,
                "A clip with no cuts or chapters produces an empty segment list");
            var queued = await QueuedMediaJobs.RunAsync(script, new QueueRecipe(JobKind.Segment, source, folder,
                "samsung_tizen_qled", false, Segment: fromScenes[0]), new Progress<RestorationProgress>(), CancellationToken.None);
            Check(File.Exists(queued) && queued.EndsWith("_escena_01.mkv"), "The production queue runner exports an independent segment");
            var manual = new MediaSegment(1, 0.5, 1.5, false, "Cut", Manual: true, Precise: true);
            var exact = await engine.ExportSegmentAsync(source, manual, folder, CancellationToken.None);
            var exactInfo = await engine.InspectAsync(exact, CancellationToken.None);
            Check(Path.GetFileName(exact) == "cuts_corte_01.mkv" && exactInfo.Codec == "ffv1" &&
                Math.Abs(exactInfo.Duration - 1) <= 0.085 && exactInfo.Audio.Count == 1,
                "Precise manual cut extracts a one-second non-keyframe range with audio");
            try
            {
                await engine.ExportSegmentAsync(source, manual with { Precise = false, Index = 2 }, folder, CancellationToken.None);
                Check(false, "A range without a keyframe must be rejected");
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("no keyframe", StringComparison.Ordinal))
            {
                Check(!File.Exists(Path.Combine(folder, "cuts_corte_02.mkv")), "A range without a keyframe leaves no output");
            }
            Check(File.ReadAllBytes(source).SequenceEqual(original), "Scene chapter generation preserves the original bytes");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
            Directory.Delete(folder);
        }
    }
}
