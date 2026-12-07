using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using FixMyVid.Next;

internal static partial class Program
{
    private static async Task LoudnessWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "r128")).FullName;
        var source = Path.Combine(folder, "quiet-with-offsets.mkv");
        var subtitles = Path.Combine(folder, "captions.srt");
        await File.WriteAllTextAsync(subtitles, "1\n00:00:00,400 --> 00:00:02,000\nSubtitle preserved\n");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x180:r=24:d=6",
            "-f", "lavfi", "-i", "aevalsrc=0.015*sin(2*PI*440*t)|0.015*sin(2*PI*440*t):c=stereo:s=44100:d=6",
            "-itsoffset", "0.125", "-f", "lavfi", "-i",
            "aevalsrc=0.02*sin(2*PI*550*t)|0.02*sin(2*PI*550*t)|0.01*sin(2*PI*440*t)|0|0|0:c=5.1:s=48000:d=5.875",
            "-f", "lavfi", "-i", "anullsrc=r=48000:cl=mono:d=6", "-i", subtitles,
            "-map", "0:v", "-map", "1:a", "-map", "2:a", "-map", "3:a", "-map", "4:s",
            "-c:v", "libx264", "-c:a", "flac", "-c:s", "srt",
            "-metadata:s:a:0", "language=spa", "-metadata:s:a:0", "title=Stereo",
            "-metadata:s:a:1", "language=eng", "-metadata:s:a:1", "title=Surround",
            "-metadata:s:a:2", "title=Silence", "-disposition:a:0", "default", "-disposition:a:1", "comment",
            "-disposition:a:2", "0", "-disposition:s:0", "forced", source);

        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var media = await engine.InspectAsync(source, CancellationToken.None);
        var token = CancellationToken.None;
        var progress = new InlineProgress(_ => { });

        Task<string> Hash(string path, string stream) =>
            Run(ffmpeg, ["-v", "error", "-xerror", "-i", path, "-map", stream,
                ..(stream == "0:s:0" ? new[] { "-c:s", "copy" } : Array.Empty<string>()), "-f", "framehash", "-"]);

        async Task<(double Integrated, double Peak)> Loudness(string path, int track)
        {
            var report = await Run(ffmpeg, "-v", "error", "-i", path, "-map", $"0:a:{track}",
                "-af", @"ebur128=metadata=1:peak=true,ametadata=mode=print:file='pipe\:1'", "-f", "null", "-");
            static double Value(Match match) => double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var integrated = Value(Regex.Matches(report, @"lavfi\.r128\.I=(-?[\d.]+)")[^1]);
            var peak = Regex.Matches(report, @"lavfi\.r128\.true_peak=([\d.]+)")
                .Select(Value).Max();
            return (integrated, 20 * Math.Log10(peak));
        }

        async Task<(double Start, int Samples, double LastPts)> Timeline(string path, int track)
        {
            using var frames = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-select_streams", $"a:{track}",
                "-show_frames", "-show_entries", "frame=pts_time,nb_samples", "-of", "json", path));
            var audioFrames = frames.RootElement.GetProperty("frames").EnumerateArray().ToArray();
            return (double.Parse(audioFrames[0].GetProperty("pts_time").GetString()!, CultureInfo.InvariantCulture),
                audioFrames.Sum(frame => frame.GetProperty("nb_samples").GetInt32()),
                double.Parse(audioFrames[^1].GetProperty("pts_time").GetString()!, CultureInfo.InvariantCulture));
        }

        var originalVideo = await Hash(source, "0:v:0");
        var originalSubtitles = await Hash(source, "0:s:0");
        var originalAudio = await Task.WhenAll(Enumerable.Range(0, 3).Select(track => Hash(source, $"0:a:{track}")));
        var originalTimelines = await Task.WhenAll(Enumerable.Range(0, 3).Select(track => Timeline(source, track)));
        var baselineRequest = new RestorationRequest(source, RestorationMode.Lanczos, 720, 0, null);
        var off = await engine.RestoreAsync(baselineRequest, media, progress, token);
        var offAudio = await Task.WhenAll(Enumerable.Range(0, 3).Select(track => Hash(off, $"0:a:{track}")));
        Check(baselineRequest.NormalizeAudioTrack is null && originalAudio.SequenceEqual(offAudio),
            "With R128 off, restoration copies every audio track including its decoded timestamps");

        var one = await engine.NormalizeAudioAsync(source, 1, progress, token);
        var quiet = await Loudness(source, 1);
        var normalized = await Loudness(one, 1);
        Check(quiet.Integrated < -29 && Math.Abs(normalized.Integrated + 23) < 0.4 && normalized.Peak <= -0.9,
            $"Selected surround track reaches {normalized.Integrated:F1} LUFS from {quiet.Integrated:F1} LUFS");
        Check(await Timeline(one, 1) == originalTimelines[1] && await Hash(one, "0:a:0") == originalAudio[0] &&
            await Hash(one, "0:a:2") == originalAudio[2] && await Hash(one, "0:v:0") == originalVideo &&
            await Hash(one, "0:s:0") == originalSubtitles,
            "Advanced R128 conversion preserves the delayed track timeline and copies untouched audio, video and subtitles");

        var all = await engine.NormalizeAudioAsync(source, RestorationEngine.AllLoudnessTracks, progress, token);
        var restoredTracks = await engine.InspectAsync(all, token);
        var stereo = await Loudness(all, 0);
        var surround = await Loudness(all, 1);
        Check(Math.Abs(stereo.Integrated + 23) < 0.4 && Math.Abs(surround.Integrated + 23) < 0.4 &&
            stereo.Peak <= -0.9 && surround.Peak <= -0.9 && await Hash(all, "0:a:2") == originalAudio[2] &&
            restoredTracks.Audio.Select(track => track.Language).Take(2).SequenceEqual(new[] { "spa", "eng" }),
            "Normalize all measures both audible tracks independently and copies the silent track");
        Check(await Timeline(all, 0) == originalTimelines[0] && await Timeline(all, 1) == originalTimelines[1] &&
            (await engine.InspectAsync(all, token)).Duration == media.Duration,
            "44100 Hz stereo and 48000 Hz surround retain their exact sample counts and duration");

        if (RestorationTools.FindRifeStream() is not null || RestorationTools.Find(RestorationMode.Rife) is not null)
        {
            var withRife = await engine.RestoreAsync(baselineRequest with { DoubleFps = true, NormalizeAudioTrack = 1 },
                media, progress, token);
            var restored = await engine.InspectAsync(withRife, token);
            Check(restored is { Width: 1280, Height: 720, Fps: "48/1" } && restored.Audio.Count == 3 &&
                await Timeline(withRife, 1) == originalTimelines[1] && Math.Abs((await Loudness(withRife, 1)).Integrated + 23) < 0.4,
                "RIFE and upscale can normalize a selected track while preserving its timestamp and sample count");
        }

        var transient = Path.Combine(folder, "crest-with-offset.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=160x90:r=24:d=6",
            "-itsoffset", "0.25", "-f", "lavfi", "-i",
            "aevalsrc='if(between(t,1,1.016),0.9,0.008)*sin(2*PI*440*t)':s=48000:d=5.75",
            "-map", "0:v", "-map", "1:a", "-c:v", "libx264", "-c:a", "flac", transient);
        var dynamic = await engine.NormalizeAudioAsync(transient, 0, progress, token);
        var crestBefore = await Loudness(transient, 0);
        var crestAfter = await Loudness(dynamic, 0);
        Check(crestBefore.Peak > -1 && crestAfter.Peak <= -0.9 && await Timeline(dynamic, 0) == await Timeline(transient, 0),
            "Peak-limited dynamic normalization retains the full sample timeline of delayed transient audio");

        var hdr = Path.Combine(folder, "quiet-hdr.mkv");
        const string master = "G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)";
        await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0", "-c", "copy", "-c:v", "libx265",
            "-vf", "zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p=bt2020:t=smpte2084:m=bt2020nc:r=limited,format=yuv420p10le",
            "-x265-params",
            $"pools=2:log-level=error:range=limited:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:master-display={master}:max-cll=1000,400", hdr);
        var hdrSource = await engine.InspectAsync(hdr, token);
        var hdrAudio = await engine.NormalizeAudioAsync(hdr, 0, progress, token);
        Check(await Hash(hdrAudio, "0:v:0") == await Hash(hdr, "0:v:0"),
            "Standalone normalization copies the HDR10 picture frame for frame");

        var hdrRestored = await engine.RestoreAsync(baselineRequest with { Source = hdr, PreserveHdr = true, NormalizeAudioTrack = 1 },
            hdrSource, progress, token);
        var hdrResult = await engine.InspectAsync(hdrRestored, token);
        var metadata = await Run(ffprobe, "-v", "error", "-select_streams", "v:0", "-read_intervals", "%+#12",
            "-show_frames", "-show_entries", "frame_side_data", "-of", "json", hdrRestored);
        Check(hdrResult is { Hdr: true, TenBit: true, Transfer: "smpte2084", Matrix: "bt2020nc", Fps: "24/1" } &&
            metadata.Contains("Mastering display metadata", StringComparison.Ordinal) &&
            metadata.Contains("Content light level metadata", StringComparison.Ordinal) &&
            await Timeline(hdrRestored, 1) == await Timeline(hdr, 1),
            "Keep HDR10 with R128 preserves picture metadata and the selected audio timeline");
    }
}
