namespace FixMyVid.Next;

internal sealed record WebExportOptions(string Container, string Codec, bool Audio, int MaxHeight = 0,
    double? MaxSeconds = null, int? MaxMegabytes = null, int SafetyMarginPercent = 6, double StartSeconds = 0)
{
    internal static bool ValidMargin(int value) => value is >= 4 and <= 20;
    internal static readonly string[] Containers = ["mp4", "webm", "mkv", "mov"];
    internal static readonly string[] Codecs = ["H.264", "HEVC", "VP9", "AV1"];
    internal static readonly (string Name, WebExportOptions Options)[] Profiles =
    [
        ("Free / manual", new("mp4", "H.264", true)),
        ("4chan · Light clip", new("webm", "VP9", false, 480, MaxMegabytes: 4)),
        ("4chan · Larger board", new("webm", "VP9", false, 720, MaxMegabytes: 8)),
        ("Discord", new("mp4", "H.264", true, 720, MaxMegabytes: 10)),
        ("Reddit", new("mp4", "H.264", true, 1080, MaxMegabytes: 100)),
        ("X", new("mp4", "H.264", true, 1080, MaxMegabytes: 64)),
        ("Telegram", new("mp4", "H.264", true, 1080, MaxMegabytes: 50))
    ];

    internal static bool Compatible(string container, string codec) => container switch
    {
        "webm" => codec is "VP9" or "AV1",
        "mov" => codec is "H.264" or "HEVC",
        "mp4" or "mkv" => Codecs.Contains(codec),
        _ => false
    };
}

internal sealed record WebExportPlan(double Seconds, int? VideoKbps, int AudioKbps, long? MaxBytes, string? Warning)
{
    internal static WebExportPlan Create(WebExportOptions options, RestorationMedia source)
    {
        if (!WebExportOptions.ValidMargin(options.SafetyMarginPercent))
            throw new InvalidOperationException("Set a Web export margin between 4% and 20% in Settings.");
        if (!WebExportOptions.Compatible(options.Container, options.Codec) || options.MaxHeight is not (0 or 1080 or 720 or 480) ||
            options.MaxSeconds is double seconds && (!double.IsFinite(seconds) || seconds <= 0) ||
            options.MaxMegabytes is <= 0)
            throw new InvalidOperationException("Choose a compatible container and codec, and positive limits.");
        if (source.Width <= 0 || !double.IsFinite(source.Duration) || source.Duration <= 0)
            throw new InvalidOperationException("A video with a known duration is required.");
        if (source.Hdr) throw new InvalidOperationException("HDR source. In Conversion, make an SDR copy, then select that copy in Web export.");
        if (!double.IsFinite(options.StartSeconds) || options.StartSeconds < 0 || options.StartSeconds >= source.Duration)
            throw new InvalidOperationException("Set In inside the source.");
        var length = Math.Min(source.Duration - options.StartSeconds, options.MaxSeconds ?? source.Duration);
        var audio = options.Audio && source.Audio.Count > 0 ? options.MaxMegabytes.HasValue ? 96 : 128 : 0;
        if (options.MaxMegabytes is not int mb) return new(length, null, audio, null, null);
        var bytes = mb * 1_000_000L;
        var rate = Math.Floor(bytes * 8d * (1 - options.SafetyMarginPercent / 100d) / length / 1000 - audio);
        if (rate < 80) throw new InvalidOperationException("The selected size leaves too little bitrate for video. Shorten the clip or raise the limit.");
        var video = (int)Math.Min(rate, 100000);
        return new(length, video, audio, bytes, video < 350 ? "Low video bitrate. Shorten the clip, raise the MB limit, or lower resolution." : null);
    }

    internal string Summary => VideoKbps is int rate
        ? $"{Seconds:0.##} s · {rate} kb/s video · {AudioKbps} kb/s audio. {Warning}".Trim()
        : $"{Seconds:0.##} s · Quality-based encoding.";
}
