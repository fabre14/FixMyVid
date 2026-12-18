using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FixMyVid.Next;

internal static partial class Program
{
    private static void BenchmarkFilter()
    {
        var main = new MainWindow();
        var panel = (Panel)main.Content;
        var search = (TextBox)main.FindName("SearchText");
        for (var i = 0; i < 10_000; i++)
            main.Library.Items.Add(new AnalysisItem
            {
                RelativePath = $"{(i < 4 ? "Alfa" : "Title")} {i:00000} S01E01.mkv", Status = "AUDIO",
                Action = "Convert audio", SelectedConversionType = "AUDIO", VideoCodec = "hevc",
                AudioCodecs = "truehd", Resolution = "3840x2160"
            });
        search.Text = " ";
        panel.Measure(new Size(1360, 750));
        panel.Arrange(new Rect(0, 0, 1360, 750));
        panel.UpdateLayout();
        var times = new List<double>();
        foreach (var query in new[] { "T", "Ti", "Tit", "Titl", "Title", "Title ", "Title 0", "Title 01", "Title 010", "Title 0100", "Title 01001", "" })
        {
            var timer = Stopwatch.StartNew();
            search.Text = query;
            panel.UpdateLayout();
            times.Add(timer.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        Console.WriteLine($"Library: 10,000 rows, 12 edits, median {(times[5] + times[6]) / 2:F2} ms, max {times[^1]:F2} ms");
        Check(main.Library.Visible.Count == 10_000, "Clearing the filter restores all rows");
        main.Close();
    }

    private static async Task LibraryCacheWorkflow(string folder, string source, int count)
    {
        Directory.CreateDirectory(folder);
        var files = Enumerable.Range(1, count).Select(i => Path.Combine(folder, $"Vídeo [{i}].mkv")).ToArray();
        foreach (var file in files) File.Copy(source, file);

        async Task<AnalysisResponse> Scan(string profile, ProbeEntry[] cache)
        {
            var request = MediaBridge.CreateRequest(script, "-BridgeAnalyze", folder, profile, false);
            request.ArgumentList.Add("-FfprobePath");
            request.ArgumentList.Add(ffprobe);
            var timer = Stopwatch.StartNew();
            var result = await new MediaTask().RunAsync<AnalysisResponse>(request, _ => { }, probes: cache);
            Console.WriteLine($"Library: {result.ProbeHits}/{count} cache hits in {timer.ElapsedMilliseconds} ms");
            Check(result.Items?.Count == count && result.Items.All(i => i.Status != "ERROR"), "Library resolves every synthetic video");
            return result;
        }

        const string samsung = "samsung_tizen_qled", lg = "lg_webos_2016_2018";
        var first = await Scan(samsung, []);
        Check(first.Probes.Length == count && first.ProbeHits == 0, "A fresh scan seeds the probe cache");
        var warm = await Scan(lg, first.Probes);
        Check(warm.ProbeHits == count && warm.ProfileName != first.ProfileName, "Switching profiles reuses metadata and evaluates the new profile");
        File.SetLastWriteTimeUtc(files[0], File.GetLastWriteTimeUtc(files[0]).AddMinutes(-1));
        var changed = await Scan(lg, warm.Probes);
        Check(changed.ProbeHits == count - 1, "A changed revision invalidates only its own probe");
        changed.Probes[0] = changed.Probes[0] with { Json = "{" };
        var repaired = await Scan(lg, changed.Probes);
        Check(repaired.ProbeHits == count - 1, "Corrupt metadata falls back to FFprobe");
        var forced = await Scan(lg, []);
        Check(forced.ProbeHits == 0 && forced.Items!.Select(i => (i.FilePath, i.Status, i.Action))
            .SequenceEqual(warm.Items!.Select(i => (i.FilePath, i.Status, i.Action))), "Forced rescan and cached analysis agree");
    }
}
