namespace FixMyVid.Next;

internal enum FieldTreatment { Automatic, Progressive, TopFirst, BottomFirst, InverseTelecine }
internal enum FieldDiagnosis { Uncertain, Progressive, TopFirst, BottomFirst, Telecine }

internal sealed partial class RestorationEngine
{
    internal async Task<FieldDiagnosis> DiagnoseFieldsAsync(string source, RestorationMedia media, CancellationToken token)
    {
        var fps = Ratio(media.Fps, '/');
        if (media.Width <= 0 || media.Duration < 2 || fps <= 0)
            return FieldDiagnosis.Uncertain;

        var frames = (int)Math.Clamp(media.Duration * fps * 0.18, 24, 120);
        var results = await Task.WhenAll(new[] { 0.15, 0.45, 0.75 }.Select(async offset =>
        {
            var report = await RunAsync(ffmpeg, ["-hide_banner", "-nostdin", "-v", "error", "-ss", Number(media.Duration * offset),
                "-threads", "2", "-i", source, "-map", "0:V:0", "-frames:v", frames.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "-vf", @"idet,metadata=mode=print:direct=1:file='pipe\:1'", "-an", "-f", "null", "-"], token).ConfigureAwait(false);
            return ClassifyFields(report, IsNtscTelecineRate(media));
        })).ConfigureAwait(false);

        var votes = results.Where(value => value != FieldDiagnosis.Uncertain).GroupBy(value => value).ToArray();
        return votes.Length == 1 && votes[0].Count() >= 2 ? votes[0].Key : FieldDiagnosis.Uncertain;
    }

    internal static FieldDiagnosis ClassifyFields(string report, bool ntscRate)
    {
        const string fieldsKey = "lavfi.idet.multiple.current_frame=";
        const string repeatsKey = "lavfi.idet.repeated.current_frame=";
        var lines = report.Split('\n').Select(value => value.Trim()).ToArray();
        var fields = lines.Where(value => value.StartsWith(fieldsKey, StringComparison.Ordinal))
            .Select(value => value[fieldsKey.Length..]).ToArray();
        var classified = fields.Count(value => value is "tff" or "bff" or "progressive");
        if (classified < 18 || classified * 2 < fields.Length) return FieldDiagnosis.Uncertain;

        if (ntscRate)
        {
            var repeated = lines.Where(value => value.StartsWith(repeatsKey, StringComparison.Ordinal))
                .Select(value => value[repeatsKey.Length..]).ToArray();
            // Hard 3:2 has a repeated top and bottom field at stable positions in each five-frame cycle.
            if (repeated.Length >= 20)
            {
                var phases = Enumerable.Range(0, 5).Select(phase => repeated.Where((_, index) => index % 5 == phase).ToArray()).ToArray();
                var top = phases.Count(phase => phase.Count(value => value == "top") >= phase.Length * 0.75);
                var bottom = phases.Count(phase => phase.Count(value => value == "bottom") >= phase.Length * 0.75);
                var neither = phases.Count(phase => phase.Count(value => value == "neither") >= phase.Length * 0.75);
                if (top == 1 && bottom == 1 && neither == 3) return FieldDiagnosis.Telecine;
            }
        }

        if (fields.Count(value => value == "tff") >= classified * 0.75) return FieldDiagnosis.TopFirst;
        if (fields.Count(value => value == "bff") >= classified * 0.75) return FieldDiagnosis.BottomFirst;
        return fields.Count(value => value == "progressive") >= classified * 0.75 ? FieldDiagnosis.Progressive : FieldDiagnosis.Uncertain;
    }

    internal static bool IsNtscTelecineRate(RestorationMedia media) => Math.Abs(Ratio(media.Fps, '/') - 30000d / 1001) < 0.015;

    internal static string FieldParity(RestorationMedia media, FieldTreatment treatment) => treatment switch
    {
        FieldTreatment.Progressive or FieldTreatment.InverseTelecine => "",
        FieldTreatment.TopFirst => "tff",
        FieldTreatment.BottomFirst => "bff",
        _ => media.Diagnosis switch
        {
            FieldDiagnosis.TopFirst => "tff",
            FieldDiagnosis.BottomFirst => "bff",
            FieldDiagnosis.Progressive or FieldDiagnosis.Telecine => "",
            _ => IsInterlaced(media) ? "auto" : ""
        }
    };
}
