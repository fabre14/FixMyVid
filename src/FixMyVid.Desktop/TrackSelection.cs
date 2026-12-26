namespace FixMyVid.Next;

public sealed class TrackOption
{
    public string Language { get; }
    public string Codec { get; }
    public TrackOption(int position, string label, string codec = "", string language = "und") { Language = language.ToUpperInvariant(); Codec = codec; Position = position; Label = label; }
    public int Position { get; }
    public string Label { get; }
    public bool IsSelected { get; set; } = true;
}
public sealed record TrackSelection(IReadOnlyList<int> VideoPositions, IReadOnlyList<int> AudioPositions, IReadOnlyList<int> SubtitlePositions, bool ConvertAudio, bool ConvertVideo, bool ToSrt = false, bool Smart = false, Dictionary<int,string>? Reviewed = null)
{
    internal static TrackSelection? FromOptions(IEnumerable<TrackOption> video, IEnumerable<TrackOption> audio,
        IEnumerable<TrackOption> subtitles, bool convertAudio, bool convertVideo)
    {
        static int[] Selected(IEnumerable<TrackOption> options) =>
            options.Where(track => track.IsSelected).Select(track => track.Position).ToArray();

        var videoPositions = Selected(video);
        return videoPositions.Length == 0 ? null :
            new(videoPositions, Selected(audio), Selected(subtitles), convertAudio, convertVideo);
    }
}

public sealed record BatchProfileSelection(bool Spanish, bool English, bool OtherAudio, bool BestAudio, bool RemoveSubtitles, bool KeepAllSubtitles, bool SubtitleSpanish, bool SubtitleEnglish, bool OtherSubtitles, bool ConvertAudio);
