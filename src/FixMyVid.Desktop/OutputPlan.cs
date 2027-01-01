using System.IO;

namespace FixMyVid.Next;

/// <summary>Summarizes the effective targets. The engine's command preview owns final paths and stream mapping.</summary>
internal sealed record OutputPlan(string Title, string Reason, string Video, string Audio, string Subtitles,
    string? FileName, string? Groups = null, string? Effective = null)
{
    internal static string Operation(AnalysisItem item, string action) =>
        action != "RECOMMENDED" ? action : item.DolbyVision ? "DOVI_HDR10" : item.SelectedConversionType;

    private static string TitleFor(string action) => action switch
    {
        "STREAMS" => "Apply track selection",
        "AUDIO" => "Fix the audio",
        "SUBS" => "Remove subtitles",
        "AUDIO_SUBS" => "Fix audio and remove subtitles",
        "VIDEO" => "Convert video to H.264",
        "VIDEO_NO_SUBS" => "Convert video and remove subtitles",
        "REMUX_CONTAINER" => "Move tracks into MKV",
        "REMUX_HEVC_TAG" => "Correct the HEVC tag",
        "DOVI_HDR10" => "Convert Dolby Vision to HDR10",
        "DOVI_SDR" => "Convert Dolby Vision to SDR",
        "SCENE_CHAPTERS" => "Create scene chapters",
        _ when ConversionWorkspace.IsHdrToSdr(action) => "Convert HDR10 to SDR",
        _ => "Review compatibility"
    };

    internal static OutputPlan Describe(IReadOnlyList<AnalysisItem> selection, List<AnalysisItem> targets, string action)
    {
        if (selection.Count > 1)
        {
            var groups = targets.GroupBy(item => Operation(item, action))
                .Select(group => $"{group.Count()}  ·  {TitleFor(group.Key)}");
            var skipped = selection.Count - targets.Count;
            var scope = skipped > 0 ? $"{skipped} excluded. Only videos eligible for this action will be processed." :
                "Each video will be saved as a separate copy.";
            return new($"{targets.Count} of {selection.Count} videos", scope, "", "", "", null, string.Join(Environment.NewLine, groups));
        }

        var file = selection.Single();
        var type = Operation(file, action);
        var edit = file.PendingTracks;
        if (edit != null && action == "RECOMMENDED" && !file.CanConvertDolbyVision &&
            (!file.HasSafeAutomaticConversion || file.Hdr10 && type is "VIDEO" or "VIDEO_NO_SUBS")) type = "STREAMS";
        var srt = edit?.ToSrt == true;
        var normalize = file.Extras?.Normalize == true;
        if (edit?.SubtitlePositions.Count > 0 && action == "RECOMMENDED")
            type = type switch { "SUBS" => "STREAMS", "REMUX_HEVC_TAG" when srt => "STREAMS", "AUDIO_SUBS" => "AUDIO", "VIDEO_NO_SUBS" => "VIDEO", _ => type };
        if (file.Extras != null && action == "RECOMMENDED" && !file.CanConvertDolbyVision &&
            (!file.HasSafeAutomaticConversion || file.Hdr10 && type is "VIDEO" or "VIDEO_NO_SUBS")) type = "STREAMS";
        var ready = targets.Count == 0 && file.Status == "OK";
        var title = ready ? "Ready to play" : targets.Count == 0 ? "Review compatibility" : TitleFor(type);
        var audio = AnalysisItem.HasTrack(file.AudioCodecs);
        var reason = ready ? "This video matches the playback profile. No conversion is needed." :
            targets.Count == 0 ? "There is no automatic fix. Check the source details or choose a different action." :
            type switch
            {
                "AUDIO" or "AUDIO_SUBS" when !audio => "No audio track was detected. Choose a different action to change the picture or subtitles.",
                "AUDIO" => "Convert the audio to AC-3 without re-encoding the picture.",
                "STREAMS" => "Save the selected tracks in one MKV copy.",
                "SUBS" => "The new copy will have no subtitle tracks. Video and audio stay unchanged.",
                "AUDIO_SUBS" => "Convert the audio to AC-3 and leave subtitles out of the copy.",
                "VIDEO" or "VIDEO_NO_SUBS" => audio ? "Re-encode the picture and convert audio to AC-3 for playback compatibility." :
                    "Re-encode the picture for playback compatibility.",
                "REMUX_CONTAINER" or "REMUX_HEVC_TAG" => "Copy the existing streams without re-encoding them.",
                "DOVI_HDR10" => "Reuse a compatible HDR10 base when possible. Otherwise the video needs re-encoding.",
                "DOVI_SDR" => "Tone map the picture for SDR playback. Requires Vulkan and NVIDIA encoding.",
                "SCENE_CHAPTERS" => "Detect scene changes and write a separate MKV with new chapter markers.",
                _ when ConversionWorkspace.IsHdrToSdr(type) => audio ? "Tone map the picture to BT.709 and convert audio to AC-3." : "Tone map the picture to BT.709.",
                _ => file.Action
            };
        string? change = type switch
        {
            "VIDEO" or "VIDEO_NO_SUBS" => "H.264",
            "DOVI_HDR10" => "HDR10",
            "DOVI_SDR" => "SDR",
            "HDR10_SDR_HEVC" => "HEVC 10-bit SDR",
            "HDR10_SDR_1080" => "H.264 SDR · up to 1080p",
            "HDR10_SDR" => "H.264 SDR",
            _ => null
        };
        var convertAudio = type is "AUDIO" or "AUDIO_SUBS" or "VIDEO" or "VIDEO_NO_SUBS" || ConversionWorkspace.IsHdrToSdr(type);
        var removeSubs = type is "SUBS" or "AUDIO_SUBS" or "VIDEO_NO_SUBS";
        removeSubs |= file.Extras?.RemoveSubtitles == true;
        if (file.Extras != null || srt)
        {
            title = "Create a custom copy";
            reason = "Review the combined changes below." + (srt ? " SRT loses styling and positioning." : "");
        }
        convertAudio |= edit?.ConvertAudio == true;
        if (edit?.ConvertVideo == true && change == null) change = "H.264";
        var writing = targets.Count > 0;
        string Track(string source, string? result)
        {
            if (!AnalysisItem.HasTrack(source)) return "None";
            return !writing ? source : result is null ? $"{source}  ·  Copy" : $"{source}  →  {result}";
        }
        // Display the intended name, never assert that it has been reserved. Dolby output depends on the base layer.
        var extension = type switch
        {
            "REMUX_HEVC_TAG" => ".mp4",
            "AUDIO" or "AUDIO_SUBS" or "SUBS" or "VIDEO_NO_SUBS" when
                Path.GetExtension(file.FileName).ToLowerInvariant() is ".mp4" or ".m4v" => ".mp4",
            _ => ".mkv"
        };
        if (srt) extension = ".mkv";
        var name = !writing || type is "DOVI_HDR10" or "SCENE_CHAPTERS" ? null :
            Path.GetFileNameWithoutExtension(file.FileName) + "_fixed" + extension;
        return new(title, reason, Track(file.VideoSummary, change),
            Track(edit is null ? file.AudioCodecs : edit.AudioPositions.Count == 0 ? "" : $"{edit.AudioPositions.Count} selected", normalize ? "−23 LUFS · AC-3" : convertAudio ? (ConversionWorkspace.IsHdrToSdr(type) ? "AC-3" : "AC-3 5.1") : null),
            Track(edit is null ? file.SubtitleCodecs : edit.SubtitlePositions.Count == 0 ? "" : $"{edit.SubtitlePositions.Count} selected", srt ? "SRT" : removeSubs ? "Remove" : null), name, Effective: writing ? type : null);
    }
}
