using System.IO;
using System.Windows.Controls;
using FixMyVid.Next;

internal static partial class Program
{
    private static void WebExportEditorWorkflow()
    {
        var editor = new WebExportEditor();
        var profile = (ComboBox)editor.FindName("Profile");
        var source = new RestorationMedia(20, 1280, 720, 16d / 9, "24/1", "progressive", "", "", "", false, false,
            [new(0, "Stereo", "")]);
        editor.SetSource(source, new HashSet<string> { "libx264", "libvpx-vp9", "aac", "libopus" });
        profile.SelectedIndex = 1;
        Check(editor.Request is { Container: "webm", Codec: "VP9", MaxMegabytes: 4, Audio: false, MaxHeight: 480 },
            "The 4chan light profile loads WebM, 480p and 4 MB");
        ((Slider)editor.FindName("ClipIn")).Value = 7;
        ((Slider)editor.FindName("ClipOut")).Value = 12;
        profile.SelectedIndex = 3;
        Check(editor.Request is { StartSeconds: 7, MaxSeconds: 5 }, "Web clip survives a destination change");
        ((Slider)editor.FindName("ClipOut")).Value = 6;
        Check(editor.Request == null, "Reversed web clip range cannot be exported");
        ((Slider)editor.FindName("ClipOut")).Value = 12;
        Check(editor.Request is { Container: "mp4", Codec: "H.264", MaxMegabytes: 10, Audio: true },
            "The Discord profile loads MP4 with audio and a 10 MB budget");
        ((TextBox)editor.FindName("Limit")).Text = "25";
        Check(editor.Request?.MaxMegabytes == 25, "A manual size override remains editable after selecting a profile");
        ((ComboBox)editor.FindName("Container")).SelectedItem = "WEBM";
        Check(editor.Request is { Codec: "VP9", Container: "webm" }, "Container selection falls back to a compatible available encoder");

        var plan = WebExportPlan.Create(new("mp4", "H.264", true, 720, 10, 3), source);
        Check(plan is { Seconds: 10, AudioKbps: 96, VideoKbps: 2160, MaxBytes: 3000000 },
            "The bitrate budget uses effective duration, audio and container overhead");
        editor.SafetyMarginPercent = 20;
        Check(editor.Request?.SafetyMarginPercent == 20 &&
            WebExportPlan.Create(new("mp4", "H.264", true, 720, 10, 3, 20), source).VideoKbps == 1824,
            "The Settings margin follows the export request and reserves more of the budget");
        var old = System.Text.Json.JsonSerializer.Deserialize<UiPreferences>("{}");
        Check(old?.EffectiveWebMargin == 6 && new UiPreferences(null, WebMarginPercent: 50).EffectiveWebMargin == 6,
            "Older and out-of-range preferences use the default Web export margin");
        try
        {
            WebExportPlan.Create(new("mp4", "H.264", true, MaxMegabytes: 3), source with { Duration = 1000 });
            Check(false, "An impossible size budget must be rejected");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("too little bitrate", StringComparison.Ordinal))
        { Check(true, "An impossible size is rejected before execution"); }
    }

    private static async Task WebExportWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "web-export")).FullName;
        var source = Path.Combine(folder, "web-source.mkv");
        try
        {
            await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=960x540:r=24:d=3",
                "-f", "lavfi", "-i", "sine=d=3", "-c:v", "libx264", "-c:a", "flac", source);
            var fingerprint = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(source));
            var engine = new RestorationEngine(ffmpeg, ffprobe);
            var output = await QueuedMediaJobs.RunAsync(script, new QueueRecipe(JobKind.WebExport, source, folder,
                "samsung_tizen_qled", false, WebExport: new("mp4", "H.264", true, 480, 2, 3, StartSeconds: 1)),
                new Progress<RestorationProgress>(), CancellationToken.None);
            var result = await engine.InspectAsync(output, CancellationToken.None);
            Check(new FileInfo(output).Length is > 0 and <= 3_000_000 &&
                result is { Codec: "h264", Height: 480, Audio.Count: 1 } && Math.Abs(result.Duration - 2) < 0.1,
                "Queued web export meets the 3 MB limit, resolution, duration, and audio settings");
            var small = await engine.ExportWebAsync(output, folder, new("webm", "VP9", false, 1080), new Progress<RestorationProgress>(),
                CancellationToken.None);
            var smallInfo = await engine.InspectAsync(small, CancellationToken.None);
            Check(smallInfo is { Codec: "vp9", Height: 480, Audio.Count: 0 },
                "WebM export removes audio and never upscales to its resolution ceiling");
            Check(fingerprint.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(source))),
                "Web export preserves the original byte for byte");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
            Directory.Delete(folder);
        }
    }
}
