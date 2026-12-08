using System.Globalization;
using System.IO;

namespace FixMyVid.Next;

internal sealed record RestorationOptions(
    RestorationMode Mode = RestorationMode.Lanczos, int TargetHeight = 1080, int Track = 0,
    int Denoise = 0, bool DoubleFps = false, DnnDevice DnnDevice = DnnDevice.Automatic,
    DeinterlaceMode Deinterlace = DeinterlaceMode.Automatic, bool KeepHdr = true,
    CleanupMode Cleanup = CleanupMode.Noise, RestorationEncoder Encoder = RestorationEncoder.Automatic,
    RestorationCodec Codec = RestorationCodec.H264, FieldTreatment Fields = FieldTreatment.Automatic,
    PreCleanupMode PreCleanup = PreCleanupMode.Off, bool ApplyDetectedCrop = false,
    int? LoudnessTrack = null);

internal sealed record RestorationOptionState(
    bool Audio, bool FixedSize, bool Interlaced, bool PreserveHdr, bool ShowDoubleFps,
    bool ShowPreCleanup, bool CanDetectCrop, string OutputSummary, string? Error,
    RestorationRequest? Request)
{
    public bool CanRun => Error is null && Request is not null;
}

internal sealed class RestorationWorkspace(string source, RestorationMedia media, bool cropOnly = false, bool loudnessOnly = false)
{
    public RestorationMedia Media { get; } = media;
    public bool CropOnly => cropOnly;
    public bool LoudnessOnly => loudnessOnly;
    public VideoCrop? DetectedCrop { get; set; }
    public double SourceFps => RestorationEngine.Ratio(Media.Fps, '/');
    public bool CanKeepHdr => RestorationEngine.CanKeepHdr(Media);
    public bool CanChooseHdr => RestorationEngine.CanToneMap(Media);
    public bool CanDetectCrop => RestorationEngine.SupportsCrop(Media) && Media.Duration >= 3;
    public bool StartOnAudio => Media.Hdr && !CanChooseHdr;
    public bool CanRecoverTelecine => RestorationEngine.IsNtscTelecineRate(Media);
    public bool HasAudio => Media.Audio.Count > 0;
    public bool HasLoudnessTrack(int? track) => track == RestorationEngine.AllLoudnessTracks
        ? HasAudio : track.HasValue && Media.Audio.Any(audio => audio.Position == track.Value);

    internal sealed record LoudnessOption(string Label, int? Track);

    public IReadOnlyList<LoudnessOption> GetLoudnessOptions()
    {
        var choices = new List<LoudnessOption> { new("Off", null) };
        if (Media.Audio.Count > 1)
            choices.Add(new("Normalize all audio tracks", RestorationEngine.AllLoudnessTracks));
        choices.AddRange(Media.Audio.Select(track => new LoudnessOption(track.Label, track.Position)));
        return choices;
    }

    public string SourceSummary
    {
        get
        {
            var format = Path.GetExtension(source).TrimStart('.').ToUpperInvariant();
            if (Media.Width <= 0 || Media.Height <= 0) return format;
            var rate = SourceFps > 0 ? $" · {SourceFps:0.##} FPS" : "";
            var color = Media.Hdr ? "HDR" : Media.TenBit ? "High-bit-depth SDR" : "SDR";
            return $"{format} · {Media.Width} × {Media.Height}{rate} · {color}".TrimStart(' ', '·');
        }
    }

    public int InitialHeight
    {
        get
        {
            if (Media.Width <= 0 || Media.Height <= 0 || (Media.Hdr && !CanChooseHdr)) return 1080;
            try { RestorationEngine.GetDimensions(Media with { Hdr = false, TenBit = false }, 1080); }
            catch (InvalidOperationException) { return 2160; }
            return 1080;
        }
    }

    public bool TryParseSampleStart(string value, CultureInfo culture, out double start) =>
        double.TryParse(value, NumberStyles.Float, culture, out start) && IsSampleStartValid(start);

    private bool IsSampleStartValid(double start) =>
        double.IsFinite(start) && start >= 0 && (start == 0 || start < Media.Duration);

    public string CropSummary => DetectedCrop is { } crop
        ? $"{crop.Width} × {crop.Height} · origin ({crop.X}, {crop.Y})"
        : "No consistent crop across the sampled sections.";

    public static async Task<(RestorationEngine Engine, RestorationMedia Media)> InspectSourceAsync(string script, string folder,
        string profileId, bool includeSubfolders, AnalysisItem item, bool inspectFields, IProgress<string> progress, CancellationToken cancellation = default)
    {
        var request = MediaBridge.CreateRequest(script, "-BridgeGetSettings", folder, profileId, includeSubfolders);
        var settings = await MediaBridge.RunAsync<SettingsBridgeResponse>(request).ConfigureAwait(false);
        if (!File.Exists(settings.FfmpegDetected) || !File.Exists(settings.FfprobeDetected))
            throw new InvalidOperationException("Set working FFmpeg and FFprobe paths in Settings.");
        var engine = new RestorationEngine(settings.FfmpegDetected, settings.FfprobeDetected);
        cancellation.ThrowIfCancellationRequested();
        var media = await engine.InspectAsync(item.FilePath, cancellation).ConfigureAwait(false);
        if (inspectFields && media.Width > 0)
        {
            progress.Report("Checking for interlacing…");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(9));
            try
            {
                var diagnosis = await engine.DiagnoseFieldsAsync(item.FilePath, media, timeout.Token).ConfigureAwait(false);
                media = media with { Diagnosis = diagnosis };
            }
            catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException)
            {
                // Manual field order stays available after an inconclusive scan.
            }
        }
        cancellation.ThrowIfCancellationRequested();
        return (engine, media with
        {
            Hdr = media.Hdr || item.Hdr10 || item.DolbyVision,
            DolbyVision = media.DolbyVision || item.DolbyVision
        });
    }

    public string DescribeMethod(RestorationMode mode, string? recommendation, bool componentAvailable)
    {
        var description = recommendation ?? mode switch
        {
            RestorationMode.Lanczos => "Fast CPU resize. Preserves proportions.",
            RestorationMode.VideoAi => "Slow film restoration. Compare faces and motion in a sample.",
            RestorationMode.AnimationAi => "AI upscale for drawn animation. Check fine lines and motion.",
            RestorationMode.Span => "Lightweight film restoration on Vulkan.",
            RestorationMode.Cugan => "Animation restoration with adjustable noise removal.",
            RestorationMode.Rife => "Doubles FPS and holds frames across hard cuts.",
            RestorationMode.Fsrcnnx or RestorationMode.Anime4K => "Fast GPU resize with an FFmpeg shader.",
            RestorationMode.Dnn => "Lightweight edge restoration. Automatic tries the GPU first.",
            RestorationMode.RnNoise => "Fast CPU dialogue cleanup. Adds a stereo track.",
            RestorationMode.Clean => "Reduces noise, blocks or banding at the source resolution.",
            _ => "Detailed dialogue cleanup. Adds a stereo track."
        };
        if (mode != RestorationMode.Dnn && RestorationTools.NeedsComponent(mode) && !componentAvailable)
            description += mode == RestorationMode.Rife ? " First download: about 432 MB." : " Downloads once on first use.";
        return description;
    }

    public RestorationOptionState Evaluate(RestorationOptions options, bool dnnInstalled, double? sample = null)
    {
        var mode = cropOnly ? RestorationMode.Lanczos : options.Mode;
        var audio = RestorationTools.IsAudio(mode);
        var interpolation = mode == RestorationMode.Rife;
        var fixedSize = interpolation || mode == RestorationMode.Clean || cropOnly;
        var preserveHdr = !audio && CanKeepHdr && options.KeepHdr;
        var canPreClean = !cropOnly && RestorationEngine.SupportsPreCleanup(mode, preserveHdr);
        var interlaced = !audio && RestorationEngine.FieldParity(Media, options.Fields).Length > 0;
        var fieldRate = interlaced && options.Deinterlace == DeinterlaceMode.Automatic && SourceFps > 0;
        var showDoubleFps = !cropOnly && !audio && !interpolation && !fieldRate && !preserveHdr;
        var combine = showDoubleFps && options.DoubleFps;
        var activeCrop = !audio && options.ApplyDetectedCrop && CanDetectCrop ? DetectedCrop : null;
        var normalize = !audio && !sample.HasValue ? options.LoudnessTrack : null;
        string summary = "";
        string? error = null;
        try
        {
            if (sample.HasValue && !IsSampleStartValid(sample.Value))
                throw new InvalidOperationException("Enter a start time inside the video.");
            if (normalize.HasValue && !HasLoudnessTrack(normalize))
                throw new InvalidOperationException("Select an available audio track for R128 normalization.");
            if (audio)
            {
                if (!Media.Audio.Any(track => track.Position == options.Track))
                    throw new InvalidOperationException(HasAudio ? "Select an audio track." : "This file has no audio tracks.");
            }
            else
            {
                if (preserveHdr && (!RestorationEngine.SupportsHdrRestoration(mode) || Media.Hdr10Plus))
                    throw new InvalidOperationException("Keep HDR10 supports Lanczos and picture cleanup. Choose SDR for AI or RIFE.");
                var (prepared, _) = RestorationEngine.PrepareVideo(Media, options.Deinterlace, !preserveHdr, preserveHdr, options.Fields);
                prepared = RestorationEngine.ApplyCrop(prepared, activeCrop).Media;
                var (width, height) = cropOnly ? (prepared.Width, prepared.Height)
                    : RestorationEngine.GetDimensions(prepared, options.TargetHeight, mode, preserveHdr);
                if (combine) RestorationEngine.GetDimensions(prepared, options.TargetHeight, RestorationMode.Rife);
                if ((combine || RestorationTools.NeedsComponent(mode)) && (prepared.Width > 1920 || prepared.Height > 1080))
                    throw new InvalidOperationException("AI video accepts sources up to 1920 × 1080.");
                var codec = options.Codec == RestorationCodec.Hevc ? "HEVC" : "H.264";
                var effectiveFps = RestorationEngine.Ratio(prepared.Fps, '/') * (interpolation || combine ? 2 : 1);
                var rate = $"{SourceFps:0.##} → {effectiveFps:0.##} FPS";
                var color = preserveHdr ? "HDR10 · HEVC Main 10" : $"SDR · {codec}";
                var details = interpolation || combine ? rate : prepared.Fps != Media.Fps ? $"{rate} · {color}" : color;
                summary = $"{width} × {height} · {details}";
                if (cropOnly && activeCrop is null)
                    error = "Apply a detected crop to continue.";
                if (mode == RestorationMode.Dnn && !dnnInstalled)
                    error = "The optional ESPCN component is missing.";
            }
        }
        catch (InvalidOperationException ex) { error = ex.Message; }

        var request = error is null
            ? new RestorationRequest(source, mode, options.TargetHeight, options.Track, sample, options.Denoise, combine,
                options.DnnDevice, options.Deinterlace, Media.Hdr && !preserveHdr, options.Cleanup, options.Encoder,
                options.Codec, preserveHdr, options.Fields, canPreClean ? options.PreCleanup : PreCleanupMode.Off,
                activeCrop, cropOnly, normalize)
            : null;
        return new(audio, fixedSize, interlaced, preserveHdr, showDoubleFps, canPreClean, CanDetectCrop, summary, error, request);
    }

    internal sealed record MethodOption(RestorationMode Mode, string Name, string Detail)
    {
        public string Label => $"{Name} · {Detail}";
    }

    internal enum Goal { Balanced, Speed, Detail, Motion, Clean, QuickAudio, DetailedAudio, Manual }
    internal sealed record GoalOption(Goal Goal, string Label);
    internal static readonly GoalOption Manual = new(Goal.Manual, "Choose a method");
    internal static readonly GoalOption[] VideoGoals =
    [
        new(Goal.Balanced, "Balanced upscale"),
        new(Goal.Speed, "Fast upscale"),
        new(Goal.Detail, "Restore more detail"),
        new(Goal.Motion, "Smoother motion"),
        new(Goal.Clean, "Clean picture · keep resolution"),
        Manual
    ];
    internal static readonly GoalOption[] AnimationGoals =
    [
        new(Goal.Balanced, "Sharpen drawn lines"),
        new(Goal.Speed, "Fast upscale"),
        new(Goal.Detail, "Clean compression noise"),
        new(Goal.Motion, "Smoother motion"),
        new(Goal.Clean, "Clean picture · keep resolution"),
        Manual
    ];
    internal static readonly GoalOption[] AudioGoals =
    [
        new(Goal.QuickAudio, "Quick dialogue cleanup"),
        new(Goal.DetailedAudio, "Reduce stronger background noise"),
        Manual
    ];

    internal static readonly MethodOption Lanczos = new(RestorationMode.Lanczos, "Lanczos", "classic upscale");
    internal static readonly MethodOption Espcn = new(RestorationMode.Dnn, "ESPCN", "lightweight neural upscale");
    internal static readonly MethodOption Motion = new(RestorationMode.Rife, "RIFE", "motion only, keep resolution");
    internal static readonly MethodOption Clean = new(RestorationMode.Clean, "Picture cleanup", "keep resolution");
    internal static readonly MethodOption[] FilmMethods =
    [
        new(RestorationMode.Fsrcnnx, "FSRCNNX", "fast GPU upscale"),
        new(RestorationMode.Span, "SPAN", "lightweight restoration"),
        new(RestorationMode.VideoAi, "Real-ESRGAN", "detailed restoration"),
        Espcn, Lanczos, Motion, Clean
    ];
    internal static readonly MethodOption[] AnimationMethods =
    [
        new(RestorationMode.Anime4K, "Anime4K", "fast GPU upscale"),
        new(RestorationMode.Cugan, "Real-CUGAN", "restoration with noise control"),
        new(RestorationMode.AnimationAi, "Real-ESRGAN", "alternative restoration"),
        Lanczos, Motion, Clean
    ];
    internal static readonly MethodOption[] AudioMethods =
    [
        new(RestorationMode.RnNoise, "RNNoise", "quick dialogue cleanup"),
        new(RestorationMode.AudioAi, "DeepFilterNet", "detailed dialogue cleanup")
    ];

    public (RestorationMode? Mode, string? Reason) Recommend(Goal goal, bool animation, bool preserveHdr, bool dnnInstalled)
    {
        return goal switch
        {
            Goal.Manual => (null, null),
            Goal.QuickAudio => (RestorationMode.RnNoise,
                "Light dialogue cleanup. Adds a stereo track."),
            Goal.DetailedAudio => (RestorationMode.AudioAi,
                "Stronger dialogue cleanup for interviews and noisy recordings."),
            Goal.Motion => (RestorationMode.Rife,
                "Smoother motion at the source resolution."),
            Goal.Clean => (RestorationMode.Clean,
                "Reduces noise, blocks or banding at the source resolution."),
            _ when preserveHdr && goal != Goal.Detail => (RestorationMode.Lanczos,
                "Classic resizing keeps the 10-bit PQ picture. Choose picture cleanup to work at the source resolution."),
            _ when Media.Width > 1920 || Media.Height > 1080 => (RestorationMode.Lanczos,
                "This source exceeds the AI input limit of 1920 × 1080. Lanczos can resize it to a larger target while keeping its proportions."),
            Goal.Speed => (RestorationMode.Lanczos,
                "Fast CPU resize for clean sources."),
            Goal.Detail when animation => (RestorationMode.Cugan,
                "Restores drawn lines and can reduce compression noise. Start with conservative cleanup to preserve fine line work."),
            _ when animation => (RestorationMode.Anime4K,
                "Fast GPU resize for drawn outlines and flat colors."),
            Goal.Detail => (RestorationMode.VideoAi,
                "Slower film restoration for soft or compressed footage."),
            _ when Media.Width <= 1024 && Media.Height <= 576 && SourceFps is > 0 and <= 120 &&
                dnnInstalled => (RestorationMode.Dnn,
                "Lightweight edge restoration for low-resolution footage."),
            _ => (RestorationMode.Span,
                "Lightweight film restoration on Vulkan.")
        };
    }

}
