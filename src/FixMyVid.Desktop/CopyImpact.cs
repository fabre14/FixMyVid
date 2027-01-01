namespace FixMyVid.Next;

internal sealed record StreamFact(string Kind, string Codec, string Language, long BitRate);

internal sealed record CopyImpact(string Summary, string Estimate, string Note)
{
    internal static string Size(double bytes) => bytes switch
    {
        <= 0 => "Unknown",
        >= 1073741824 => $"{bytes / 1073741824:0.##} GiB",
        >= 1048576 => $"{bytes / 1048576:0.#} MiB",
        _ => $"{bytes / 1024:0.#} KiB"
    };
    public static CopyImpact For(AnalysisItem source, string? action, TrackSelection? selection = null)
    {
        if (action == null) return new("No output planned", "—", "Choose a fix to see the result.");
        if (action == "DOVI_HDR10") return new("HDR10 base if available · otherwise encode", "Variable", "Depends on the Dolby Vision base layer.");
        var edit = selection ?? source.PendingTracks;
        bool video = edit?.ConvertVideo == true || action is "VIDEO" or "VIDEO_NO_SUBS" or "DOVI_SDR" || ConversionWorkspace.IsHdrToSdr(action);
        bool encodeAll = source.Extras?.Normalize == true || action is "AUDIO" or "AUDIO_SUBS" or "VIDEO" or "VIDEO_NO_SUBS" || ConversionWorkspace.IsHdrToSdr(action);
        bool audio = (encodeAll || edit?.ConvertAudio == true) && edit?.AudioPositions.Count != 0 && AnalysisItem.HasTrack(source.AudioCodecs);
        bool remove = source.Extras?.RemoveSubtitles == true || action is "SUBS" or "AUDIO_SUBS" or "VIDEO_NO_SUBS";
        var summary = video ? "Encode video" : "Copy video";
        if (audio) summary += !encodeAll && edit?.Smart == true ? " · Convert DTS / TrueHD" : " · Encode audio";
        if (edit?.ToSrt == true) summary += " · Convert to SRT";
        if (!video && !audio && edit?.ToSrt != true) summary = "Stream copy · no re-encoding";
        if (video) return new(summary, "Variable", "Quality-based video encoding has no fixed output bitrate.");
        double total = source.SourceBytes;
        var unknown = new CopyImpact(summary, "Unknown", "Missing stream bitrate or duration. No reliable estimate.");
        if (total <= 0 || source.StreamFacts.Length == 0) return unknown;
        foreach (var group in source.StreamFacts.GroupBy(t => t.Kind))
        {
            var keep = group.Key switch { "audio" => edit?.AudioPositions, "video" => edit?.VideoPositions, "subtitle" => edit?.SubtitlePositions, _ => null };
            int i = 0;
            foreach (var t in group)
            {
                bool drop = (keep != null && !keep.Contains(i)) || (remove && t.Kind == "subtitle");
                i++;
                bool convert = t.Kind == "audio" && audio && (encodeAll || edit?.Smart != true || t.Codec is "dts" or "truehd");
                if (t.Kind == "subtitle" && !drop && edit?.ToSrt == true) return unknown;
                if (!drop && !convert) continue;
                if (t.BitRate <= 0 || source.DurationSeconds is not > 0) return unknown;
                total += ((drop ? 0 : 640000) - t.BitRate) * source.DurationSeconds.Value / 8d;
            }
        }
        return total <= 0 ? unknown : new(summary, "≈ " + Size(total), "Approximate · uses source size and full-duration stream bitrates. Container overhead may differ.");
    }
}