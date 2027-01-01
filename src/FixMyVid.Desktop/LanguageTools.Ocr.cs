using System.IO;
using System.Globalization;
namespace FixMyVid.Next;

public partial class LanguageTools
{
    internal async Task<List<Caption>> Recognize(LanguageTrack track, string? source = null)
    {
        var home = Path.Combine(AppContext.BaseDirectory, "tools", "ocr");
        var exe = Path.Combine(home, "tesseract.exe");
        var lang = track.Lang switch { "und" or "en" or "eng" => "eng", "es" or "spa" => "spa", _ => "" };
        if (lang == "") throw new InvalidDataException("OCR supports English and Spanish. Select the correct OCR language in Subtitle Station.");
        if (!File.Exists(exe) || !File.Exists(Path.Combine(home, "tessdata", lang + ".traineddata")))
            throw new InvalidDataException("The bundled OCR engine or language files are missing. Repair the installation.");
        foreach (var runtime in new[] { "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll" })
        {
            if (!File.Exists(Path.Combine(home, runtime)) && !File.Exists(Path.Combine(Environment.SystemDirectory, runtime)))
                throw new InvalidDataException("OCR requires the Microsoft Visual C++ x64 Redistributable. Install it from Microsoft and reopen Fix My Vid.");
        }
        var dir = Directory.CreateTempSubdirectory("FixMyVid-");
        try
        {
            Status.Text = "Decoding subtitle images…";
            await Tool(tools.FfmpegDetected, "-nostdin", "-y", "-v", "error", "-i", source ?? SourceFile, "-filter_complex",
                $"[0:s:{track.Index}]format=gbrap,premultiply=inplace=1,format=gray,negate,mpdecimate=hi=1:lo=1:frac=0[out]",
                "-map", "[out]", "-fps_mode", "passthrough", "-enc_time_base", "1:1000", "-frame_pts", "1", Path.Combine(dir.FullName, "%d.png"));
            var frames = dir.GetFiles("*.png").Select(f => (file: f, ms: long.Parse(Path.GetFileNameWithoutExtension(f.Name)))).OrderBy(f => f.ms).ToArray();
            List<Caption> result = [];
            var listFile = Path.Combine(dir.FullName, "frames.txt");
            const int chunk = 32;
            for (int first = 0; first < frames.Length; first += chunk)
            {
                await Dispatcher.InvokeAsync(() => Status.Text = $"Recognizing {lang} · {first + 1} / {frames.Length}");
                var batch = frames.Skip(first).Take(chunk).ToArray();
                await File.WriteAllLinesAsync(listFile, batch.Select(f => f.file.FullName));
                var tsv = await Tool(exe, listFile, "stdout", "--tessdata-dir", Path.Combine(home, "tessdata"), "-l", lang, "--psm", "6", "-c", "tessedit_create_tsv=1");
                var rows = tsv.Split('\n').Select(l => l.TrimEnd().Split('\t')).ToArray();
                if (rows.Count(r => r[0] == "1") != batch.Length) throw new InvalidDataException("Incomplete OCR results. Check the image track.");
                for (int page = 1; page <= batch.Length; page++)
                {
                    int i = first + page - 1;
                    var words = rows.Where(w => w.Length >= 12 && w[0] == "5" && w[1] == page.ToString()).ToList();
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
            }
            if (result.Count == 0) throw new InvalidDataException("No readable text recognized. Check language data and contrast.");
            return result;
        }
        finally { dir.Delete(true); }
    }
}
