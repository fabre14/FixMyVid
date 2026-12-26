using System.Diagnostics;

namespace FixMyVid.Next;

internal sealed record FixExtras(bool Normalize, bool RemoveSubtitles);

internal sealed record ConversionScope(int HdrCount, int TotalCount, int DolbyVisionCount, bool ContainsHdr,
    bool AllHaveAudio, bool AllHaveSubtitles, bool CanCrop = true)
{
    public static ConversionScope FromFiles(IReadOnlyCollection<AnalysisItem> files) =>
        new(files.Count(item => item.CanToneMap), files.Count, files.Count(item => item.CanConvertDolbyVision),
            files.Any(item => item.Hdr10 || item.DolbyVision),
            files.All(item => item.PendingTracks?.AudioPositions.Count != 0 && AnalysisItem.HasTrack(item.AudioCodecs)),
            files.All(item => item.PendingTracks?.SubtitlePositions.Count != 0 && item.PendingTracks?.ToSrt != true && AnalysisItem.HasTrack(item.SubtitleCodecs)),
            files.Count == 1 && files.First().DurationSeconds is null or >= 3);

    public string DefaultAction => DolbyVisionCount > 0 ? "DOVI_HDR10" : HdrCount > 0 ? "HDR10_SDR_HEVC" : "";

    public bool Offers(string? type) => type switch
    {
        // A manual stream operation is rejected by the bridge if even one source lacks that track.
        "AUDIO" => AllHaveAudio,
        "SUBS" => AllHaveSubtitles,
        "AUDIO_SUBS" => AllHaveAudio && AllHaveSubtitles,
        "VIDEO_NO_SUBS" when !AllHaveSubtitles => false,
        "NORMALIZE_R128" => TotalCount == 1 && AllHaveAudio,
        "CROP_BARS" => TotalCount == 1 && CanCrop,
        "SCENE_CHAPTERS" => TotalCount == 1,
        "DOVI_HDR10" or "DOVI_SDR" => DolbyVisionCount > 0,
        "VIDEO" or "VIDEO_NO_SUBS" => !ContainsHdr && HdrCount == 0 && DolbyVisionCount == 0,
        _ when ConversionWorkspace.IsHdrToSdr(type) => HdrCount > 0,
        _ => true
    };

    public ConversionActionState Describe(string? type)
    {
        var dolby = ConversionWorkspace.IsDolbyAction(type);
        var specialized = type is "CROP_BARS" or "NORMALIZE_R128";
        var scope = specialized ? "1 selected video" : dolby
            ? $"{DolbyVisionCount} of {TotalCount} selected · Dolby Vision"
            : ConversionWorkspace.IsHdrToSdr(type) ? $"{HdrCount} of {TotalCount} selected · HDR10" : $"{TotalCount} selected";
        var description = type switch
        {
            "DOVI_HDR10" => "Reuses a verified HDR10 base or re-encodes with Vulkan and NVIDIA. Keeps audio and subtitles.",
            "DOVI_SDR" => "SDR BT.709 · HEVC Main 10. Requires Vulkan and NVIDIA for video encoding.",
            "HDR10_SDR_HEVC" => "SDR BT.709 · HEVC Main 10 at source resolution. AC-3 audio and copied subtitles.",
            "HDR10_SDR" => "SDR BT.709 · 8-bit H.264 at source resolution. AC-3 audio and copied subtitles.",
            "HDR10_SDR_1080" => "SDR BT.709 · 8-bit H.264, up to 1080p. AC-3 audio and copied subtitles.",
            "VIDEO" or "VIDEO_NO_SUBS" => "H.264 video for SDR sources.",
            "CROP_BARS" => "Detect persistent black bars and review the proposed crop.",
            "NORMALIZE_R128" => "Two-pass EBU R128 · −23 LUFS. Select one or all audio tracks.",
            "SCENE_CHAPTERS" => "Detect scene changes and write a separate MKV with new chapter markers and copied streams.",
            "REMUX_CONTAINER" => "Changes the container and copies the original streams.",
            _ => "Review output paths and stream changes before converting."
        };
        var action = type switch { "CROP_BARS" => "Review crop", "NORMALIZE_R128" => "Choose audio tracks", _ => "Continue" };
        return new(Offers(type), !specialized, dolby, action, scope, description);
    }
}

internal sealed record ConversionActionState(bool Available, bool CanPreview, bool ShowDolbyQuality,
    string ActionLabel, string Scope, string Description);

internal static class ConversionWorkspace
{
    public static bool IsHdrToSdr(string? type) => type?.StartsWith("HDR10_SDR", StringComparison.Ordinal) == true;
    public static bool IsDolbyAction(string? type) => type is "DOVI_HDR10" or "DOVI_SDR";

    public static List<AnalysisItem> GetTargets(List<AnalysisItem> selected, string? type) =>
        IsDolbyAction(type) ? selected.Where(item => item.CanConvertDolbyVision).ToList() :
        IsHdrToSdr(type) ? selected.Where(item => item.CanToneMap).ToList() :
        type == "RECOMMENDED" ? selected.Where(item => item.Extras != null || item.PendingTracks != null || item.CanConvertDolbyVision || (item.HasSafeAutomaticConversion &&
            (!item.Hdr10 || item.SelectedConversionType is not ("VIDEO" or "VIDEO_NO_SUBS")))).ToList() :
        string.IsNullOrWhiteSpace(type) ? selected.Where(item => item.HasSafeAutomaticConversion).ToList() : selected;

    public static string Summary(int selected, List<AnalysisItem> targets)
    {
        var summary = targets.Count switch
        {
            0 => selected == 0 ? "Select a video." : "No automatic fix.",
            1 when targets[0].CanConvertDolbyVision => "Dolby Vision → HDR10. Reuses an HDR10 base when possible.",
            1 => targets[0].Action,
            _ => "Applies the recommended fix to each eligible video."
        };
        if (targets.Count > 0 && targets.Count < selected)
            summary += $" Applies to {targets.Count} of {selected} selected videos.";
        return summary;
    }

    public static ProcessStartInfo PrepareConversion(string script, string folder, string profileId, bool includeSubfolders,
        IEnumerable<AnalysisItem> files, string? type, string dolbyQuality, bool preview = false)
    {
        var request = MediaBridge.CreateRequest(script, preview ? "-BridgePreviewConvert" : "-BridgeConvert",
            folder, profileId, includeSubfolders);
        if (!string.IsNullOrWhiteSpace(type)) AddOption(request, "-BridgeConversionType", type);
        if (IsDolbyAction(type) || type == "RECOMMENDED") AddOption(request, "-BridgeDolbyQuality", dolbyQuality);
        var sources = files.ToList();
        var edits = sources.Where(file => file.PendingTracks != null || file.Extras != null)
            .Select(file => new { file.FilePath, Tracks = file.PendingTracks, file.Extras }).ToArray();
        if (edits.Length > 0) AddOption(request, "-BridgeTrackPlans", System.Text.Json.JsonSerializer.Serialize(edits));
        AddFiles(request, sources.Select(file => file.FilePath));
        return request;
    }

    public static ProcessStartInfo PrepareTrackSelection(string script, string folder, string profileId, bool includeSubfolders,
        IEnumerable<string> files, TrackSelection selection)
    {
        var request = MediaBridge.CreateRequest(script, "-BridgeApplyTracks", folder, profileId, includeSubfolders);
        MediaBridge.AddPositions(request, "-BridgeVideoPosition", selection.VideoPositions);
        MediaBridge.AddPositions(request, "-BridgeAudioPosition", selection.AudioPositions);
        MediaBridge.AddPositions(request, "-BridgeSubtitlePosition", selection.SubtitlePositions);
        if (selection.ConvertAudio) request.ArgumentList.Add("-BridgeConvertAudio");
        if (selection.ConvertVideo) request.ArgumentList.Add("-BridgeConvertVideo");
        AddFiles(request, files);
        return request;
    }

    public static ProcessStartInfo PrepareLanguageProfile(string script, string folder, string profileId, bool includeSubfolders,
        IEnumerable<AnalysisItem> files, BatchProfileSelection selection)
    {
        var request = MediaBridge.CreateRequest(script, "-BridgeApplyLanguageProfile", folder, profileId, includeSubfolders);
        AddLanguages("-BridgeAudioLanguage", selection.Spanish, selection.English);
        AddLanguages("-BridgeProfileSubtitleLanguage", selection.SubtitleSpanish, selection.SubtitleEnglish);
        if (selection.OtherAudio) request.ArgumentList.Add("-BridgeKeepOtherAudio");
        if (selection.BestAudio) request.ArgumentList.Add("-BridgeKeepBestAudio");
        if (selection.RemoveSubtitles) request.ArgumentList.Add("-BridgeRemoveAllSubtitles");
        if (selection.KeepAllSubtitles) request.ArgumentList.Add("-BridgeKeepAllSubtitles");
        if (selection.OtherSubtitles) request.ArgumentList.Add("-BridgeKeepOtherSubtitles");
        if (selection.ConvertAudio) request.ArgumentList.Add("-BridgeConvertAudio");
        AddFiles(request, files.Select(file => file.FilePath));
        return request;

        void AddLanguages(string flag, bool spanish, bool english)
        {
            if (!spanish && !english) return;
            request.ArgumentList.Add(flag);
            if (spanish) request.ArgumentList.Add("spa");
            if (english) request.ArgumentList.Add("eng");
        }
    }

    private static void AddFiles(ProcessStartInfo request, IEnumerable<string> files)
    {
        request.ArgumentList.Add("-BridgeFilePath");
        foreach (var file in files) request.ArgumentList.Add(file);
    }

    private static void AddOption(ProcessStartInfo request, string flag, string value)
    {
        request.ArgumentList.Add(flag);
        request.ArgumentList.Add(value);
    }
}
