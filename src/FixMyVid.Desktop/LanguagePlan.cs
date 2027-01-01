using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FixMyVid.Next;

internal record LanguageTrack(string Kind, int Index, string Lang, string Codec, string Name, bool Sdh, bool Forced)
{
    public bool Image => Codec is "dvd_subtitle" or "hdmv_pgs_subtitle";
    public override string ToString() => $"{Index + 1} · {Lang} · {Codec} {(Forced ? "forced" : "")} {(Sdh ? "SDH" : "")} {Name}";
    internal static LanguageTrack[] Read(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new List<LanguageTrack>();
        foreach (var stream in doc.RootElement.GetProperty("streams").EnumerateArray())
        {
            string Field(JsonElement obj, string key) => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var v) ? v.ToString() : "";
            stream.TryGetProperty("tags", out var tags);
            stream.TryGetProperty("disposition", out var flags);
            var kind = Field(stream, "codec_type");
            var name = Field(tags, "title");
            var lang = Field(tags, "language").ToLowerInvariant();
            result.Add(new(kind, result.Count(t => t.Kind == kind), lang == "" ? "und" : lang, Field(stream, "codec_name"), name,
                Field(flags, "hearing_impaired") == "1" || Regex.IsMatch(name, @"(?i)\b(sdh|cc|hearing impaired)\b"),
                Field(flags, "forced") == "1" || Regex.IsMatch(name, @"(?i)\bforced\b")));
        }
        return result.ToArray();
    }
    internal static LanguageTrack[] Pick(IEnumerable<LanguageTrack> tracks, string rule)
    {
        var all = tracks.ToArray();
        if (rule.Trim() == "*") return all;
        var selected = new List<LanguageTrack>();
        foreach (var lang in rule.ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct())
        {
            var matches = all.Where(t => t.Lang == lang).ToList();
            if (matches.Count == 0) throw new InvalidDataException($"Missing {lang}");
            selected.AddRange(matches);
        }
        return selected.ToArray();
    }
}

internal class Caption(long start, long end, string text, bool unsure = false) : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public void Refresh()=>PropertyChanged?.Invoke(this,new(null));
    public long Start = start, End = end;
    public string Original = text, Text = text;
    public bool Uncertain {get;set;} = unsure;
    public string Timing => $"{Time(Start)} → {Time(End)}";
    public string ShortText => (Uncertain?"⚠ ":"")+Text.Replace('\n',' ');
    public string Label => $"{(Uncertain ? "⚠ " : "")}{Time(Start)}   {Text.Split('\n')[0]}";
    internal static string Time(long ms) => $"{ms / 3600000:00}:{ms / 60000 % 60:00}:{ms / 1000 % 60:00},{ms % 1000:000}";
    internal static long Millis(string value) => (long)TimeSpan.Parse(value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture).TotalMilliseconds;
    internal static List<Caption> Parse(string raw)
    {
        if (raw.Contains('\uFFFD') || raw.Contains('\0')) throw new InvalidDataException("Check subtitle encoding. Use UTF-8.");
        return Regex.Split(raw.Replace("\r", "").Trim(), @"\n[ \t]*\n+").Select(block =>
        {
            var m = Regex.Match(block, @"^(?:\d+[ \t]*\n)?(\d\d:\d\d:\d\d[,.]\d{3})\s+-->\s+(\d\d:\d\d:\d\d[,.]\d{3})[^\n]*\n(.+)$", RegexOptions.Singleline);
            if (!m.Success) throw new InvalidDataException("Invalid SRT cue or encoding.");
            var cue = new Caption(Millis(m.Groups[1].Value), Millis(m.Groups[2].Value), m.Groups[3].Value);
            if (cue.End <= cue.Start) throw new InvalidDataException("Invalid duration.");
            return cue;
        }).ToList();
    }
    internal static void Adjust(List<Caption> cues, long offset, long drift)
    {
        long first = cues.First().Start, span = cues.Last().Start - first;
        if (span + drift <= 0 && drift != 0) throw new InvalidDataException("Invalid drift.");
        long Fix(long t) => checked(t + offset + (span > 0 ? (long)Math.Round((t - first) * (double)drift / span) : 0));
        if (cues.Any(c => Fix(c.Start) < 0 || Fix(c.End) <= Fix(c.Start) || Fix(c.End) >= 86400000)) throw new InvalidDataException("Adjustment outside valid time range.");
        foreach (var c in cues) (c.Start, c.End) = (Fix(c.Start), Fix(c.End));
    }
    internal static string Render(IEnumerable<Caption> cues) => string.Join("\n", cues.Select((c, i) =>
        $"{i + 1}\n{Time(c.Start)} --> {Time(c.End)}\n{c.Text.Replace("\r", "").Trim()}\n"));
    internal static string Guess(string text)
    {
        var words = Regex.Matches(text.ToLowerInvariant(), @"\p{L}+").Select(m => m.Value).ToArray();
        var scores = new[] { "eng the you are and this is that for with", "spa el la que los por una para con como", "fra le et les est des une dans pas vous", "deu die der das und ist ich ein sie nicht", "ita il gli che per non della sono del hai", "por não uma os com para dos eu você sim" }.Select(s => s.Split(' ')).Select(w => (w[0], n: words.Count(w.Skip(1).Contains))).OrderByDescending(x => x.n).ToArray();
        return scores[0].n >= 3 && scores[0].n > scores[1].n ? scores[0].Item1 : "und";
    }
}