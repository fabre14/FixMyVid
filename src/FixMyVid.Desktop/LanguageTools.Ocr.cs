using System.IO;
using System.Globalization;
namespace FixMyVid.Next;

public partial class LanguageTools
{
    internal async Task<List<Caption>> Recognize(LanguageTrack track, string? source = null)
    {
        var exe = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
            .Where(Path.IsPathFullyQualified).Select(dir => Path.Combine(dir, "tesseract.exe")).FirstOrDefault(File.Exists)
            ?? throw new InvalidOperationException("Install Tesseract with language data and add its folder to PATH. Restart Fix My Vid.");
        var dir = Directory.CreateTempSubdirectory("FixMyVid-");
        try
        {
            Status.Text = "Decoding subtitle images…";
            await Tool(tools.FfmpegDetected, "-nostdin", "-y", "-v", "error", "-i", source ?? SourceFile, "-filter_complex",
                $"[0:s:{track.Index}]format=gbrap,premultiply=inplace=1,format=gray,negate,mpdecimate=hi=1:lo=1:frac=0[out]",
                "-map", "[out]", "-fps_mode", "passthrough", "-enc_time_base", "1:1000", "-frame_pts", "1", Path.Combine(dir.FullName, "%d.png"));
            var frames = dir.GetFiles("*.png").Select(f => (file: f, ms: long.Parse(Path.GetFileNameWithoutExtension(f.Name)))).OrderBy(f => f.ms).ToArray();
            var lang = track.Lang switch { "und" or "en" => "eng", "es" => "spa", "fre" => "fra", "ger" => "deu", _ => track.Lang };
            List<Caption> result = [];
            for (int i = 0; i < frames.Length; i++)
            {
                await Dispatcher.InvokeAsync(() => Status.Text = $"Recognizing {lang} · {i + 1} / {frames.Length}");
                var tsv = await Tool(exe, frames[i].file.FullName, "stdout", "-l", lang, "--psm", "6", "tsv");
                var words = tsv.Split('\n').Select(l => l.TrimEnd().Split('\t')).Where(w => w.Length >= 12 && w[0] == "5").ToList();
                if (words.Count == 0) continue;
                var text = string.Join("\n", words.GroupBy(w => (w[2], w[3], w[4])).Select(line => string.Join(" ", line.Select(w => w[11]))));
                bool uncertain = words.Any(w => double.Parse(w[10], CultureInfo.InvariantCulture) < 85);
                var start = Math.Max(0, frames[i].ms);
                long end = i + 1 < frames.Length ? frames[i + 1].ms : start + 2000;
                if (end - start > 60000)
                {
                    end = start + 2000;
                    uncertain = true;
                }
                if (end > start) result.Add(new(start, end, text, uncertain || i + 1 == frames.Length));
            }
            if (result.Count == 0) throw new InvalidDataException("No readable text recognized. Check language data and contrast.");
            return result;
        }
        finally { dir.Delete(true); }
    }
}
