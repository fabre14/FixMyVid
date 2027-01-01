using System.ComponentModel;

namespace FixMyVid.Next;

internal sealed record ProfileOption(string Id, string Name, string Brand);
internal sealed record UiPreferences(string? ProfileId, bool QueueByDefault = false, int WebMarginPercent = 6, string? ExportFolder = null)
{
    internal int EffectiveWebMargin => WebExportOptions.ValidMargin(WebMarginPercent) ? WebMarginPercent : 6;
}
internal sealed record ProbeEntry(string Key, string Json);
internal sealed class AnalysisResponse
{
    public string? Error { get; set; }
    public string? ProfileName { get; set; }
    public List<AnalysisItem>? Items { get; set; }
    public ProbeEntry[] Probes { get; set; } = [];
    public int ProbeHits { get; set; }
}
internal sealed class ConversionResponse { public string? Error { get; set; } public int Converted { get; set; } public string[] OutputPaths { get; set; } = []; }
internal sealed class ConversionPreviewResponse { public string? Error { get; set; } public List<ConversionPlanItem>? Plans { get; set; } }
internal sealed class ConversionProgress { public int Index { get; set; } public int Total { get; set; } public string Path { get; set; } = ""; public int FilePercent { get; set; } }
internal sealed class TrackInspectionResponse { public string? Error { get; set; } public List<TrackBridgeItem>? Items { get; set; } }
internal sealed class TrackBridgeItem { public string Language { get; set; } = "und"; public string Codec { get; set; } = ""; public string Type { get; set; } = ""; public int Position { get; set; } public string Label { get; set; } = ""; }
internal sealed class SubtitleResponse { public string? Error { get; set; } public int Completed { get; set; } }
internal sealed class BatchSubtitleResponse { public string? Error { get; set; } public int Completed { get; set; } public int Skipped { get; set; } }
internal sealed class BatchMatchResponse { public string? Error { get; set; } public List<BatchMatchItem>? Matches { get; set; } }
internal sealed class BatchMatchItem { public string FilePath { get; set; } = ""; public string RelativePath { get; set; } = ""; public string SrtPath { get; set; } = ""; public string Status { get; set; } = ""; public string? EpisodeKey { get; set; } }
internal sealed class SettingsBridgeResponse { public string? Error { get; set; } public bool HasOpenSubtitlesApiKey { get; set; } public string FfmpegPath { get; set; } = "ffmpeg"; public string FfprobePath { get; set; } = "ffprobe"; public string FfmpegDetected { get; set; } = ""; public string FfprobeDetected { get; set; } = ""; public bool PostConversionValidation { get; set; } }
internal sealed class OpenSubtitlesSearchResponse { public string? Error { get; set; } public List<OpenSubtitleResult>? Results { get; set; } }
internal sealed class OpenSubtitlesDownloadResponse { public string? Error { get; set; } public string OutputPath { get; set; } = ""; }
internal sealed class RenamePreviewResponse { public string? Error { get; set; } public List<RenamePreviewEntry>? Entries { get; set; } }
internal sealed class RenameApplyResponse { public string? Error { get; set; } public int Renamed { get; set; } public int SidecarsRenamed { get; set; } }
internal sealed class TvmazeSearchResponse { public string? Error { get; set; } public List<TvmazeShow>? Shows { get; set; } }
internal sealed class AnalysisItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        private MediaHealth? _health;
        private bool _selected;

        public MediaHealth? Health
        {
            get => _health;
            set
            {
                if (_health == value) return;
                _health = value;
                PropertyChanged?.Invoke(this, new(nameof(Health)));
                PropertyChanged?.Invoke(this, new(nameof(HealthLabel)));
            }
        }
        public bool SelectedForAction
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                PropertyChanged?.Invoke(this, new(nameof(SelectedForAction)));
            }
        }

        internal FixExtras? Extras { get; set; }
        internal TrackSelection? PendingTracks { get; set; }
        public string HealthLabel => Health?.Severity.ToString() ?? "—";
        public string FilePath { get; set; } = "";
        public string RelativePath { get; set; } = "";
        [System.Text.Json.Serialization.JsonIgnore]
        public string FileName => System.IO.Path.GetFileName(RelativePath);
        public long SourceBytes {get;set;}
        public StreamFact[] StreamFacts {get;set;}=[];
        public double? DurationSeconds { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string LibrarySummary
        {
            get
            {
                var duration = DurationSeconds is > 0 and < 86400000 && DurationSeconds is double seconds
                    ? StudioWorkspace.Duration(TimeSpan.FromSeconds(seconds)) : "";
                var folder = System.IO.Path.GetDirectoryName(RelativePath);
                return string.Join("  ·  ", new[] { Resolution, VideoRange, VideoCodec.ToUpperInvariant(), duration, folder }
                    .Where(part => !string.IsNullOrWhiteSpace(part)));
            }
        }
        public string Container { get; set; } = "";
        public string VideoCodec { get; set; } = "";
        public bool Hdr10 { get; set; }
        public bool DolbyVision { get; set; }
        public string FrameRate { get; set; } = "";
        public string PixelFormat { get; set; } = "";
        public string FrameRateLabel => RestorationEngine.Ratio(FrameRate, '/') is > 0 and var fps ? $"{fps:0.##} FPS" : "";
        public string Resolution { get; set; } = "";
        internal static bool HasTrack(string? codecs) => !string.IsNullOrWhiteSpace(codecs) && codecs is not ("—" or "-");
        public string AudioCodecs { get; set; } = "";
        public string SubtitleCodecs { get; set; } = "";
        public string Status { get; set; } = "";
        public List<string> Reasons { get; set; } = [];
        public string Action { get; set; } = "";
        public string SelectedConversionType { get; set; } = "";
        public string VideoDimensions => string.Join(" · ", new[] { VideoCodec.ToUpperInvariant(), Resolution }.Where(value => !string.IsNullOrWhiteSpace(value)));
        public string VideoRange => DolbyVision ? "Dolby Vision" : Hdr10 ? "HDR10" : "";
        public string VideoSummary => string.IsNullOrEmpty(VideoRange) ? VideoDimensions : $"{VideoDimensions} · {VideoRange}";
        public string MediaSummary => new[] { AudioCodecs, SubtitleCodecs }.Where(value => !string.IsNullOrWhiteSpace(value)).DefaultIfEmpty("—").Aggregate((left, right) => $"{left} · {right}");
        public string RecommendedOutput => Status == "ERROR" ? "—" : CanConvertDolbyVision ? "HDR10 copy" :
            HasSafeAutomaticConversion && (!Hdr10 || SelectedConversionType is not ("VIDEO" or "VIDEO_NO_SUBS")) ? "Fixed copy" : "—";
        public string RecommendedOutputHint => RecommendedOutput == "—" ? "No automatic output planned." : "Expected output for the recommended fix. Preview the command for its path.";
        public string DisplayStatus => Status switch
        {
            "OK" => "Compatible",
            "REVISAR" => "Review",
            "ERROR" => "Error",
            "REMUX" => "Remux",
            "AUDIO" => "Audio fix",
            "SUBS" => "Subtitle fix",
            "AUDIO_SUBS" => "Track fix",
            "VIDEO" => "Video fix",
            _ => Status
        };
        public bool HasSafeAutomaticConversion => !string.IsNullOrWhiteSpace(SelectedConversionType) && SelectedConversionType != "NONE";
        public bool CanToneMap => Hdr10 && !DolbyVision && Status != "ERROR";
        public bool CanConvertDolbyVision => DolbyVision && Status != "ERROR";
        public bool CanFixCompatibility => Status != "ERROR" && (HasSafeAutomaticConversion || CanToneMap || CanConvertDolbyVision);
    }
