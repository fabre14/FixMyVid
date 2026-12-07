using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;

namespace FixMyVid.Next;

public partial class RestorationWindow : Window
{
    private readonly string _source;
    private readonly RestorationEngine _engine;
    private readonly RestorationMedia _media;
    private readonly bool _cropOnly;
    private readonly bool _loudnessOnly;
    private sealed record LoudnessOption(string Label, int? Track);
    private int? LoudnessTrack => (LoudnessCombo.SelectedItem as LoudnessOption)?.Track;
    private VideoCrop? _detectedCrop;
    private CancellationTokenSource? _job;
    private string? _result;
    private RestorationRequest? _sampleRequest;
    private string? _comparison;
    private readonly RestorationSampleEstimates _estimates = new();
    private bool _ready;
    private bool _changingMethods;
    private string? _recommendation;
    private sealed record MethodOption(RestorationMode Mode, string Name, string Detail)
    {
        public string Label => $"{Name} · {Detail}";
    }

    private enum Goal { Balanced, Speed, Detail, Motion, Clean, QuickAudio, DetailedAudio, Manual }
    private sealed record GoalOption(Goal Goal, string Label);
    private static readonly GoalOption Manual = new(Goal.Manual, "Choose a method");
    private static readonly GoalOption[] VideoGoals =
    [
        new(Goal.Balanced, "Balanced upscale"),
        new(Goal.Speed, "Fast upscale"),
        new(Goal.Detail, "Restore more detail"),
        new(Goal.Motion, "Smoother motion"),
        new(Goal.Clean, "Clean picture · keep resolution"),
        Manual
    ];
    private static readonly GoalOption[] AnimationGoals =
    [
        new(Goal.Balanced, "Sharpen drawn lines"),
        new(Goal.Speed, "Fast upscale"),
        new(Goal.Detail, "Clean compression noise"),
        new(Goal.Motion, "Smoother motion"),
        new(Goal.Clean, "Clean picture · keep resolution"),
        Manual
    ];
    private static readonly GoalOption[] AudioGoals =
    [
        new(Goal.QuickAudio, "Quick dialogue cleanup"),
        new(Goal.DetailedAudio, "Reduce stronger background noise"),
        Manual
    ];

    private static readonly MethodOption Lanczos = new(RestorationMode.Lanczos, "Lanczos", "classic upscale");
    private static readonly MethodOption Espcn = new(RestorationMode.Dnn, "ESPCN", "lightweight neural upscale");
    private static readonly MethodOption Motion = new(RestorationMode.Rife, "RIFE", "motion only, keep resolution");
    private static readonly MethodOption Clean = new(RestorationMode.Clean, "Picture cleanup", "keep resolution");
    private static readonly MethodOption[] FilmMethods =
    [
        new(RestorationMode.Fsrcnnx, "FSRCNNX", "fast GPU upscale"),
        new(RestorationMode.Span, "SPAN", "lightweight restoration"),
        new(RestorationMode.VideoAi, "Real-ESRGAN", "detailed restoration"),
        Espcn, Lanczos, Motion, Clean
    ];
    private static readonly MethodOption[] AnimationMethods =
    [
        new(RestorationMode.Anime4K, "Anime4K", "fast GPU upscale"),
        new(RestorationMode.Cugan, "Real-CUGAN", "restoration with noise control"),
        new(RestorationMode.AnimationAi, "Real-ESRGAN", "alternative restoration"),
        Lanczos, Motion, Clean
    ];
    private static readonly MethodOption[] AudioMethods =
    [
        new(RestorationMode.RnNoise, "RNNoise", "quick dialogue cleanup"),
        new(RestorationMode.AudioAi, "DeepFilterNet", "detailed dialogue cleanup")
    ];

    internal RestorationWindow(string source, RestorationEngine engine, RestorationMedia media, bool cropOnly = false, bool loudnessOnly = false)
    {
        _source = source;
        _engine = engine;
        _media = media;
        _cropOnly = cropOnly;
        _loudnessOnly = loudnessOnly;
        InitializeComponent();
        var loudnessChoices = new List<LoudnessOption> { new("Off", null) };
        if (media.Audio.Count > 1)
            loudnessChoices.Add(new("Normalize all audio tracks", RestorationEngine.AllLoudnessTracks));
        loudnessChoices.AddRange(media.Audio.Select(track => new LoudnessOption(track.Label, track.Position)));
        LoudnessCombo.ItemsSource = loudnessChoices;
        LoudnessCombo.SelectedIndex = 0;
        if (loudnessOnly)
        {
            Title = WindowHeading.Text = "Normalize audio loudness";
            StartButton.Content = "Convert normalized copy";
            SampleButton.Visibility = Visibility.Collapsed;
        }
        if (cropOnly)
        {
            Title = WindowHeading.Text = "Crop black bars";
            StartButton.Content = "Convert cropped copy";
            MediaKindOptions.Visibility = GoalOptions.Visibility = ContentOptions.Visibility = Visibility.Collapsed;
        }
        SourceText.Text = Path.GetFileName(source);
        SourceText.ToolTip = source;
        var format = Path.GetExtension(source).TrimStart('.').ToUpperInvariant();
        var sourceInfo = new List<string> { format };
        if (media.Width > 0 && media.Height > 0)
        {
            sourceInfo.Add($"{media.Width} × {media.Height}");
            if (SourceFps > 0) sourceInfo.Add($"{SourceFps:0.##} FPS");
            sourceInfo.Add(media.Hdr ? "HDR" : media.TenBit ? "High-bit-depth SDR" : "SDR");
        }
        SourceFormatText.Text = string.Join(" · ", sourceInfo.Where(value => value.Length > 0));
        if (media.Width > 0 && media.Height > 0 && (!media.Hdr || RestorationEngine.CanToneMap(media)))
        {
            try { RestorationEngine.GetDimensions(media with { Hdr = false, TenBit = false }, 1080); }
            catch (InvalidOperationException) { SizeCombo.SelectedIndex = 2; }
        }
        TrackCombo.ItemsSource = media.Audio;
        TrackCombo.SelectedIndex = media.Audio.Count > 0 ? 0 : -1;
        if (media.Hdr && !RestorationEngine.CanToneMap(media))
            AudioTab.IsChecked = true;
        KeepHdrOption.IsEnabled = RestorationEngine.CanKeepHdr(media);
        if (!KeepHdrOption.IsEnabled) HdrCombo.SelectedIndex = 1;
        TelecineOption.IsEnabled = RestorationEngine.IsNtscTelecineRate(media);
        FieldDiagnosisText.Text = media.Diagnosis switch
        {
            FieldDiagnosis.TopFirst => "Sampled picture · top field first",
            FieldDiagnosis.BottomFirst => "Sampled picture · bottom field first",
            FieldDiagnosis.Progressive => "Sampled picture · progressive",
            FieldDiagnosis.Telecine => "Sampled picture · 3:2 telecine. Select Recover 23.976 FPS to restore the film cadence.",
            _ when RestorationEngine.IsInterlaced(media) => "Sampling was inconclusive. Automatic uses the track's interlace flags.",
            _ => "Sampling was inconclusive. Select a field order if you see combing in the preview."
        };
        FieldOptions.Header = media.Diagnosis switch
        {
            FieldDiagnosis.TopFirst => "Field order · top first detected",
            FieldDiagnosis.BottomFirst => "Field order · bottom first detected",
            FieldDiagnosis.Telecine => "Field order · telecine detected",
            _ => "Field order"
        };
        _ready = true;
        UpdateMethods();
        Closing += (_, args) =>
        {
            if (_job is null) return;
            args.Cancel = true;
            _job.Cancel();
        };
    }

    private MethodOption? SelectedMethod => ModeCombo.SelectedItem as MethodOption;
    private RestorationMode Mode => _cropOnly ? RestorationMode.Lanczos : SelectedMethod?.Mode ?? RestorationMode.Lanczos;
    private VideoCrop? ActiveCrop => !RestorationTools.IsAudio(Mode) && ApplyCropCheck.IsChecked == true ? _detectedCrop : null;
    private double SourceFps => RestorationEngine.Ratio(_media.Fps, '/');
    private DeinterlaceMode Deinterlace => DeinterlaceCombo.SelectedIndex == 1 ? DeinterlaceMode.KeepFrameRate : DeinterlaceMode.Automatic;
    private FieldTreatment Fields => (FieldTreatment)FieldCombo.SelectedIndex;
    private bool Interlaced => RestorationEngine.FieldParity(_media, Fields).Length > 0;
    private bool FieldRate => Interlaced && Deinterlace == DeinterlaceMode.Automatic && SourceFps > 0;
    private bool PreserveHdr => RestorationEngine.CanKeepHdr(_media) && HdrCombo.SelectedIndex == 0;
    private bool Combine => !_cropOnly && !RestorationTools.IsAudio(Mode) && Mode != RestorationMode.Rife && !FieldRate && !PreserveHdr && DoubleFpsCheck.IsChecked == true;
    private RestorationCodec Codec => CodecCombo.SelectedIndex == 1 ? RestorationCodec.Hevc : RestorationCodec.H264;
    private int TargetHeight => SizeCombo.SelectedIndex switch { 0 => 720, 2 => 2160, _ => 1080 };

    private void Options_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready && !_changingMethods) UpdateOptions();
    }

    private void Group_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) UpdateMethods();
    }

    private void Goal_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready && !_changingMethods) ApplyGoal();
    }

    private void Hdr_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready && !_changingMethods) ApplyGoal();
    }

    private void UpdateMethods()
    {
        var audio = AudioTab.IsChecked == true;
        _changingMethods = true;
        var previousMethod = SelectedMethod;
        var previousGoal = GoalCombo.SelectedItem as GoalOption;
        var animation = ContentCombo.SelectedIndex == 1;
        var methods = audio ? AudioMethods : animation ? AnimationMethods : FilmMethods;
        var goals = audio ? AudioGoals : animation ? AnimationGoals : VideoGoals;
        if (!ReferenceEquals(ModeCombo.ItemsSource, methods))
        {
            ModeCombo.ItemsSource = methods;
            ModeCombo.SelectedItem = previousMethod is not null && methods.Contains(previousMethod) ? previousMethod : methods[0];
        }
        if (!ReferenceEquals(GoalCombo.ItemsSource, goals))
        {
            GoalCombo.ItemsSource = goals;
            GoalCombo.SelectedItem = goals.FirstOrDefault(option => option.Goal == previousGoal?.Goal) ?? goals[0];
        }
        _changingMethods = false;
        ContentOptions.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
        ApplyGoal();
    }

    private void ApplyGoal()
    {
        var goal = (GoalCombo.SelectedItem as GoalOption)?.Goal ?? Goal.Manual;
        var (mode, recommendation) = Recommend(goal);
        _recommendation = recommendation;
        _changingMethods = true;
        if (mode.HasValue)
            ModeCombo.SelectedItem = ModeCombo.Items.Cast<MethodOption>().First(option => option.Mode == mode.Value);
        _changingMethods = false;
        MethodOptions.Visibility = mode.HasValue ? Visibility.Collapsed : Visibility.Visible;
        GuideTitle.Visibility = mode.HasValue ? Visibility.Visible : Visibility.Collapsed;
        UpdateOptions();
    }

    private (RestorationMode? Mode, string? Reason) Recommend(Goal goal)
    {
        var animation = ContentCombo.SelectedIndex == 1;
        return goal switch
        {
            Goal.Manual => (null, null),
            Goal.QuickAudio => (RestorationMode.RnNoise,
                "Fast cleanup for light, steady noise around voices. Adds a stereo track so you can compare it with the original mix."),
            Goal.DetailedAudio => (RestorationMode.AudioAi,
                "Try this for interviews or recordings with more intrusive noise. Sample a section with dialogue and music to check what the cleanup keeps."),
            Goal.Motion => (RestorationMode.Rife,
                "Adds frames to smooth motion at the source resolution. Sample a scene with fast movement or cuts."),
            Goal.Clean => (RestorationMode.Clean,
                "Reduce noise, blocks or banding at the source resolution. Compare a detailed scene to check how much texture the cleanup keeps."),
            _ when PreserveHdr && goal != Goal.Detail => (RestorationMode.Lanczos,
                "Classic resizing keeps the 10-bit PQ picture. Choose picture cleanup to work at the source resolution."),
            _ when _media.Width > 1920 || _media.Height > 1080 => (RestorationMode.Lanczos,
                "This source exceeds the AI input limit of 1920 × 1080. Lanczos can resize it to a larger target while keeping its proportions."),
            Goal.Speed => (RestorationMode.Lanczos,
                "A fast resize with no AI component or GPU requirement. A good fit when the picture already looks clean."),
            Goal.Detail when animation => (RestorationMode.Cugan,
                "Restores drawn lines and can reduce compression noise. Start with conservative cleanup to preserve fine line work."),
            _ when animation => (RestorationMode.Anime4K,
                "A fast GPU method for drawn outlines and flat colors. Use Clean compression noise for old or heavily compressed animation."),
            Goal.Detail => (RestorationMode.VideoAi,
                "Try this on soft or compressed footage when detail matters more than speed. Compare faces and motion in the sample before processing the full file."),
            _ when _media.Width <= 1024 && _media.Height <= 576 && SourceFps is > 0 and <= 120 &&
                RestorationTools.Find(RestorationMode.Dnn) is not null => (RestorationMode.Dnn,
                "A lightweight starting point for low-resolution footage. ESPCN improves edges and can run on a GPU or CPU."),
            _ => (RestorationMode.Span,
                "A starting point for restoring detail in film and TV. SPAN uses a Vulkan GPU. Use Fast upscale for a CPU-only resize.")
        };
    }

    private void UpdateOptions()
    {
        if (_loudnessOnly)
        {
            foreach (UIElement option in Options.Children)
                option.Visibility = option == LoudnessOptions ? Visibility.Visible : Visibility.Collapsed;
            LoudnessHint.Text = _media.Audio.Count > 0
                ? "EBU R128 · −23 LUFS · selected audio encoded as FLAC. The other streams are copied to MKV."
                : "This file has no audio tracks.";
            StartButton.IsEnabled = LoudnessTrack.HasValue;
            return;
        }

        var audio = RestorationTools.IsAudio(Mode);
        var interpolation = Mode == RestorationMode.Rife;
        var clean = Mode == RestorationMode.Clean;
        var fixedSize = interpolation || clean || _cropOnly;
        VideoOptions.Visibility = audio || fixedSize ? Visibility.Collapsed : Visibility.Visible;
        InterpolationText.Visibility = fixedSize ? Visibility.Visible : Visibility.Collapsed;
        CleanupOptions.Visibility = clean ? Visibility.Visible : Visibility.Collapsed;
        PreCleanupOptions.Visibility = !_cropOnly && RestorationEngine.SupportsPreCleanup(Mode, PreserveHdr) ? Visibility.Visible : Visibility.Collapsed;
        DeinterlaceOptions.Visibility = !audio && Interlaced ? Visibility.Visible : Visibility.Collapsed;
        HdrOptions.Visibility = !audio && RestorationEngine.CanToneMap(_media) ? Visibility.Visible : Visibility.Collapsed;
        FieldOptions.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
        VideoEncodingOptions.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
        CodecCombo.Visibility = PreserveHdr ? Visibility.Collapsed : Visibility.Visible;
        NoiseOptions.Visibility = Mode == RestorationMode.Cugan ? Visibility.Visible : Visibility.Collapsed;
        DnnOptions.Visibility = Mode == RestorationMode.Dnn ? Visibility.Visible : Visibility.Collapsed;
        AudioOptions.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
        LoudnessOptions.Visibility = !audio && _media.Audio.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DoubleFpsCheck.Visibility = _cropOnly || audio || interpolation || FieldRate || PreserveHdr ? Visibility.Collapsed : Visibility.Visible;
        CropOptions.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
        DetectCropButton.IsEnabled = RestorationEngine.SupportsCrop(_media) && _media.Duration >= 3;
        ApplyCropCheck.IsEnabled = _detectedCrop.HasValue;
        if (!DetectCropButton.IsEnabled && !audio)
            CropHint.Text = "Detection needs a supported, unrotated video of at least three seconds.";
        var description = _recommendation ?? (Mode switch
        {
            RestorationMode.Lanczos => "Fast. Scales the picture while keeping its proportions. Existing softness and compression artifacts stay visible.",
            RestorationMode.VideoAi => "Slow. Reconstructs edges and textures in SDR film or TV. Check faces and motion for artificial detail or flicker. A full film can take hours.",
            RestorationMode.AnimationAi => "Slower than Lanczos. A model tuned for drawn animation can improve line work. Check motion and fine lines in the sample.",
            RestorationMode.Span => "Lightweight AI upscale for film and TV. Compare fine detail and motion with Lanczos and Real-ESRGAN. Like those upscalers, it processes each frame independently.",
            RestorationMode.Cugan => "AI upscale for drawn animation. Start with conservative noise removal. Strong filtering can clean compressed footage but may erase fine lines.",
            RestorationMode.Rife => "Creates one frame between each pair. The picture becomes smoother at the original resolution (24 → 48 FPS, 30 → 60 FPS). Hard cut detection helps avoid blends between shots. Check fast motion in the sample.",
            RestorationMode.Fsrcnnx => "Fast GPU upscale for film and TV. A lightweight shader reconstructs edges inside FFmpeg. Compare fine detail with Lanczos or SPAN.",
            RestorationMode.Dnn => "Lightweight AI for SDR film and TV. Reconstructs brightness detail frame by frame and preserves color. Automatic tries the GPU first. CPU can be slower. Use a sample to compare sharpness and check motion.",
            RestorationMode.Anime4K => "Fast GPU upscale for drawn animation. A lightweight shader sharpens lines inside FFmpeg. Compare motion and outlines with Real-CUGAN.",
            RestorationMode.RnNoise => "Fast CPU cleanup inside FFmpeg. Reduces noise around dialogue and adds a stereo AAC track. The original audio stays available for comparison.",
            RestorationMode.Clean => "Reduces noise, compression blocks or bands in gradients at the original resolution.",
            _ => "Moderate CPU processing. Reduces noise around dialogue and may soften effects or music. Adds a stereo AAC track and retains the original mix. The sample contains both tracks for comparison."
        });
        var missingDnn = Mode == RestorationMode.Dnn && RestorationTools.Find(Mode) is null;
        if (missingDnn)
            description += " This copy of Fix My Vid is missing the optional Windows x64 DNN component.";
        else if (RestorationTools.NeedsComponent(Mode) && !ComponentAvailable(Mode))
            description += Mode == RestorationMode.Rife
                ? " The first download is about 432 MB. Processing runs locally."
                : " The component downloads once. Processing runs locally.";
        if (Combine)
            description += " RIFE streams its frames to the next stage. The AI tools can still use temporary frame batches.";
        if (!audio && !_media.Hdr && _media.TenBit)
            description += " High-bit-depth SDR is dithered to 8-bit for processing.";
        var available = audio && _media.Audio.Count > 0;
        StatusText.Text = audio && !available ? "This file has no audio tracks." : "";
        if (!audio)
        {
            try
            {
                if (PreserveHdr && (!RestorationEngine.SupportsHdrRestoration(Mode) || _media.Hdr10Plus))
                    throw new InvalidOperationException("For HDR10 output choose Lanczos or picture cleanup. Choose SDR to use AI or RIFE.");
                var (prepared, _) = RestorationEngine.PrepareVideo(_media, Deinterlace, !PreserveHdr, PreserveHdr, Fields);
                prepared = RestorationEngine.ApplyCrop(prepared, ActiveCrop).Media;
                var (width, height) = _cropOnly ? (prepared.Width, prepared.Height)
                    : RestorationEngine.GetDimensions(prepared, TargetHeight, Mode, PreserveHdr);
                if (Combine) RestorationEngine.GetDimensions(prepared, TargetHeight, RestorationMode.Rife);
                available = (!Combine && !RestorationTools.NeedsComponent(Mode)) || (prepared.Width <= 1920 && prepared.Height <= 1080);
                var codec = Codec == RestorationCodec.Hevc ? "HEVC" : "H.264";
                var preparedFps = RestorationEngine.Ratio(prepared.Fps, '/');
                var rate = $"{SourceFps:0.##} → {preparedFps * (interpolation || Combine ? 2 : 1):0.##} FPS";
                var color = PreserveHdr ? "HDR10 · HEVC Main 10" : $"SDR · {codec}";
                var details = interpolation || Combine ? rate : prepared.Fps != _media.Fps ? $"{rate} · {color}" : color;
                var dimensions = available ? $"{width} × {height} · {details}" : "AI video accepts sources up to 1920 × 1080.";
                if (fixedSize) InterpolationText.Text = dimensions;
                else DimensionsText.Text = dimensions;
            }
            catch (InvalidOperationException ex)
            {
                if (fixedSize) InterpolationText.Text = ex.Message;
                else DimensionsText.Text = ex.Message;
            }
        }
        if (_recommendation is not null)
        {
            GuideTitle.Text = available ? $"Recommended · {SelectedMethod?.Name}" : SelectedMethod?.Name;
            if (!audio && _media.Hdr && !RestorationEngine.CanToneMap(_media))
                description = "Picture restoration supports SDR and verified HDR10. Use Audio to clean a track in this file.";
            else if (!audio && _media.Hdr && !PreserveHdr)
                description += " Converts HDR10 to SDR BT.709.";
        }
        if (_cropOnly)
        {
            GuideTitle.Visibility = Visibility.Collapsed;
            description = "Review the detected crop and apply it to a new MKV. The video is re-encoded at the cropped size and full-file conversions copy audio and subtitles.";
        }
        else if (!audio && !clean && PreserveHdr)
            description += " Pre-cleanup is available with SDR output.";
        DescriptionText.Text = description;
        SampleButton.IsEnabled = StartButton.IsEnabled = available && !missingDnn && (!_cropOnly || ActiveCrop is not null);
    }

    private async void Sample_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(SampleStartText.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var start) ||
            !double.IsFinite(start) || start < 0 || (start > 0 && start >= _media.Duration))
        {
            StatusText.Text = "Enter a start time inside the video.";
            return;
        }
        await RunAsync(start);
    }

    private async void Start_Click(object sender, RoutedEventArgs e) => await RunAsync(null);

    private async Task RunAsync(double? sample)
    {
        if (_job is not null) return;
        var denoise = NoiseCombo.SelectedIndex switch { 0 => -1, 2 => 3, _ => 0 };
        var dnnDevice = DnnDeviceCombo.SelectedIndex switch
        {
            1 => DnnDevice.DirectMl,
            2 => DnnDevice.OpenVino,
            3 => DnnDevice.OnnxCpu,
            _ => DnnDevice.Automatic
        };
        var request = new RestorationRequest(_source, Mode, TargetHeight, TrackCombo.SelectedIndex, sample, denoise, Combine, dnnDevice,
            Deinterlace, _media.Hdr && !PreserveHdr, (CleanupMode)CleanupCombo.SelectedIndex,
            EncoderCombo.SelectedIndex == 0 ? RestorationEncoder.Automatic : RestorationEncoder.Software, Codec,
            !RestorationTools.IsAudio(Mode) && PreserveHdr, Fields,
            !_cropOnly && RestorationEngine.SupportsPreCleanup(Mode, PreserveHdr) ? (PreCleanupMode)PreCleanupCombo.SelectedIndex : PreCleanupMode.Off,
            ActiveCrop, _cropOnly, sample is null && !RestorationTools.IsAudio(Mode) ? LoudnessTrack : null);
        using var job = new CancellationTokenSource();
        _job = job;
        Options.IsEnabled = SampleButton.IsEnabled = StartButton.IsEnabled = false;
        OpenButton.Visibility = Visibility.Collapsed;
        CompareButton.Visibility = Visibility.Collapsed;
        _comparison = null;
        _sampleRequest = null;
        CancelButton.Content = "Cancel job";
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.IsIndeterminate = true;
        StatusText.Text = "Preparing restoration…";
        var timer = Stopwatch.StartNew();
        var metrics = sample.HasValue && !RestorationTools.IsAudio(request.Mode) ? new RestorationMetrics() : null;
        var backends = new HashSet<string>();
        string? encoder = null;
        var progress = new Progress<RestorationProgress>(update =>
        {
            if (_job != job || job.IsCancellationRequested) return;
            if (update.Backend is not null)
            {
                if (update.Status.StartsWith("Output encoder ·", StringComparison.Ordinal)) encoder = update.Backend;
                else backends.Add(update.Backend);
            }
            StatusText.Text = update.Status;
            ProgressBar.IsIndeterminate = update.Percent is null;
            ProgressBar.Value = update.Percent ?? 0;
        });
        string status;
        try
        {
            _result = _loudnessOnly
                ? await _engine.NormalizeAudioAsync(_source, LoudnessTrack!.Value, progress, job.Token)
                : await _engine.RestoreAsync(request, _media, progress, job.Token, metrics);
            OpenButton.Visibility = Visibility.Visible;
            if (sample.HasValue && !RestorationTools.IsAudio(request.Mode))
            {
                _sampleRequest = request;
                CompareButton.Visibility = Visibility.Visible;
            }
            status = sample.HasValue
                ? $"Sample ready in {Math.Max(1, Math.Round(timer.Elapsed.TotalSeconds))} s. {(RestorationTools.IsAudio(request.Mode) ? "Switch audio tracks in your player to compare." : "Video-only preview. Compare it with the same point in the source.")}"
                : $"Saved beside the original: {Path.GetFileName(_result)}";
            if (encoder is not null) backends.Add(encoder);
            if (metrics?.SampleTiming() is { } timing)
                status += _estimates.Add(request, string.Join("|", backends.Order(StringComparer.Ordinal)), timing, _media.Duration);
            if (metrics is { RifeInterpolated: > 0 } or { RifeCutRepeats: > 0 })
            {
                var rife = metrics;
                status += $" RIFE interpolated {rife.RifeInterpolated:N0} frames and held {rife.RifeCutRepeats:N0} cuts.";
            }
            if (metrics?.MostlyLowMotion == true)
                status += " Little movement in this sample. Compare another scene for a broader estimate.";
            if (backends.Count > 0) status += $" ({string.Join(" · ", backends)})";
        }
        catch (Exception) when (job.IsCancellationRequested) { status = "Restoration cancelled."; }
        catch (Exception ex) { status = ex.Message; }
        finally
        {
            _job = null;
            Options.IsEnabled = true;
            CancelButton.Content = "Close";
            ProgressBar.Visibility = Visibility.Collapsed;
            UpdateOptions();
        }
        StatusText.Text = status;
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_result is null) return;
        try { Process.Start(new ProcessStartInfo(_result) { UseShellExecute = true }); }
        catch (Exception ex) { StatusText.Text = $"{_result}\n{ex.Message}"; }
    }

    private static bool ComponentAvailable(RestorationMode mode) =>
        RestorationTools.Find(mode) is not null || (mode == RestorationMode.Rife && RestorationTools.FindRifeStream() is not null);

    private async void Compare_Click(object sender, RoutedEventArgs e)
    {
        if (_job is not null || _sampleRequest is null || _result is null) return;
        using var job = new CancellationTokenSource();
        _job = job;
        Options.IsEnabled = SampleButton.IsEnabled = StartButton.IsEnabled = OpenButton.IsEnabled = CompareButton.IsEnabled = false;
        CancelButton.Content = "Cancel job";
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.IsIndeterminate = true;
        var status = "Comparison ready. Before is on the left and after is on the right.";
        try
        {
            StatusText.Text = "Preparing side-by-side comparison…";
            if (_comparison is null || !File.Exists(_comparison))
                _comparison = await _engine.CompareSampleAsync(_sampleRequest, _media, _result, job.Token);
            job.Token.ThrowIfCancellationRequested();
            Process.Start(new ProcessStartInfo(_comparison) { UseShellExecute = true });
        }
        catch (Exception) when (job.IsCancellationRequested) { status = "Comparison cancelled."; }
        catch (Exception ex) { status = ex.Message; }
        finally
        {
            _job = null;
            Options.IsEnabled = OpenButton.IsEnabled = CompareButton.IsEnabled = true;
            CancelButton.Content = "Close";
            ProgressBar.Visibility = Visibility.Collapsed;
            UpdateOptions();
            StatusText.Text = status;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_job is null) Close();
        else _job.Cancel();
    }
}
