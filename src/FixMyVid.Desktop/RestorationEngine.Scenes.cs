using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace FixMyVid.Next;

internal sealed partial class RestorationEngine
{
    internal async Task<double[]> DetectScenesAsync(string source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var process = Start(ffmpeg, ["-nostdin", "-nostats", "-v", "info", "-xerror", "-i", source,
            "-map", "0:V:0", "-an", "-sn", "-dn", "-vf", "scdet=threshold=12", "-f", "null", "-"]);
        using var cancellation = token.Register(() => Stop(process));
        var stderr = process.StandardError.ReadToEndAsync();
        await CheckExitAsync(process, stderr, token).ConfigureAwait(false);
        var cuts = Regex.Matches(await stderr.ConfigureAwait(false), @"lavfi\.scd\.time:\s*(-?[\d.]+)")
            .Select(match => Numeric(match.Groups[1].Value)).Where(time => time > 0).Order();
        var result = new List<double>();
        foreach (var cut in cuts)
            if (cut - (result.Count > 0 ? result[^1] : 0) >= 1) result.Add(cut);
        return [..result];
    }

    internal async Task<(string? Output, int Chapters)> WriteSceneChaptersAsync(string source, CancellationToken token)
    {
        var media = await InspectAsync(source, token).ConfigureAwait(false);
        if (!double.IsFinite(media.Duration) || media.Duration <= 0)
            throw new InvalidOperationException("The video needs a known duration.");
        var cuts = (await DetectScenesAsync(source, token).ConfigureAwait(false))
            .Where(cut => cut < media.Duration - 1).ToArray();
        if (cuts.Length == 0) return (null, 0);
        double[] boundaries = [0, ..cuts, media.Duration];
        var metadata = new StringBuilder(";FFMETADATA1\n");
        for (var index = 0; index < boundaries.Length - 1; index++)
        {
            var start = (long)Math.Round(boundaries[index] * 1000);
            var end = (long)Math.Round(boundaries[index + 1] * 1000);
            metadata.Append(CultureInfo.InvariantCulture,
                $"[CHAPTER]\nTIMEBASE=1/1000\nSTART={start}\nEND={end}\ntitle=Scene {index + 1}\n");
        }

        var sourceBase = Path.Combine(Path.GetDirectoryName(source)!, Path.GetFileNameWithoutExtension(source));
        var output = sourceBase + "_chapters.mkv";
        for (var counter = 1; File.Exists(output); counter++) output = $"{sourceBase}_chapters_{counter}.mkv";
        var id = Guid.NewGuid().ToString("N");
        var partial = Path.Combine(Path.GetDirectoryName(source)!, $".fixmyvid-{id}.mkv");
        var chapterFile = Path.Combine(Path.GetTempPath(), $"fixmyvid-{id}.ffmeta");
        try
        {
            await File.WriteAllTextAsync(chapterFile, metadata.ToString(), token).ConfigureAwait(false);
            await RunAsync(ffmpeg, ["-nostdin", "-v", "error", "-xerror", "-n", "-i", source, "-f", "ffmetadata", "-i", chapterFile,
                "-map", "0", "-map_metadata", "0", "-map_chapters", "1", "-c", "copy", partial], token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(partial, output);
            return (output, boundaries.Length - 1);
        }
        finally
        {
            MediaBridge.TryDelete(chapterFile);
            MediaBridge.TryDelete(partial);
        }
    }
}
