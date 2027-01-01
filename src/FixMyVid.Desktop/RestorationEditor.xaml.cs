using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using static FixMyVid.Next.RestorationWorkspace;

namespace FixMyVid.Next;

public partial class RestorationEditor : UserControl
{
    internal Action<RestorationRequest?, int?>? QueueRequested { get; set; }
    internal event Action? ActionStateChanged;
    internal bool CanRun { get; private set; }
    internal bool IsWorking => _job is not null;
    internal Task RunFullAsync() => RunAsync(null);
    internal void Cancel() => _job?.Cancel();

    private void SetCanRun(bool canRun)
    {
        CanRun = SampleButton.IsEnabled = canRun;
        ActionStateChanged?.Invoke();
    }

    internal Func<bool>? TryReserveForeground { get; set; }
    internal Action<Func<WorkflowPreset?>>? WorkflowRequested { get; set; }
    internal void EnablePresets() => PresetsButton.Visibility = Visibility.Visible;
    internal Action<bool>? ForegroundChanged { get; set; }
    private readonly string _source;
    private readonly RestorationEngine _engine;
    private readonly RestorationMedia _media;
    private readonly RestorationWorkspace _workspace;
    internal Action<string>? ActivityReported { get; set; }
    private int? LoudnessTrack => (LoudnessCombo.SelectedItem as LoudnessOption)?.Track;
    private CancellationTokenSource? _job;
    private string? _result;
    private RestorationRequest? _sampleRequest;
    private string? _comparison;
    private readonly RestorationSampleEstimates _estimates = new();
    private bool _ready;
    private bool _changingMethods;
    private string? _recommendation;
    internal RestorationEditor(string source, RestorationEngine engine, RestorationMedia media, bool cropOnly = false, bool loudnessOnly = false)
    {
        _source = source;
        _engine = engine;
        _media = media;
        _workspace = new(source, media, cropOnly, loudnessOnly);
        InitializeComponent();
        SampleSlider.Maximum = Math.Max(0, media.Duration - 0.1);
        Strip.Attach(SampleSlider, null, (time, token) => engine.ReadSplitFrameAsync(source,time,token));
        Loaded += (_, _) => RefreshSampleFrame();
        Unloaded += (_, _) => _sampleFrame?.Cancel();
        LoudnessCombo.ItemsSource = _workspace.GetLoudnessOptions();
        LoudnessCombo.SelectedIndex = 0;
        AdvancedPicture.IsExpanded = cropOnly || _workspace.CanChooseHdr;
        if (loudnessOnly)
        {
            AdvancedPicture.Visibility = Visibility.Collapsed;
            EditorNavigation.Visibility = SampleButton.Visibility = SampleTime.Visibility = OptionSummary.Visibility = Visibility.Collapsed;
            CropOptions.Visibility = Visibility.Collapsed;
        }
        if (cropOnly)
        {
            EditorNavigation.Visibility = GoalOptions.Visibility = Visibility.Collapsed;
        }
        SourceNameText.Text = Path.GetFileName(source);
        SourceNameText.ToolTip = source;
        SourceFormatText.Text = _workspace.SourceSummary;
        if (_workspace.InitialHeight == 2160) SizeCombo.SelectedIndex = 2;
        TrackCombo.ItemsSource = media.Audio;
        TrackCombo.SelectedIndex = _workspace.HasAudio ? 0 : -1;
        if (_workspace.StartOnAudio) AudioTab.IsChecked = true;
        KeepHdrOption.IsEnabled = _workspace.CanKeepHdr;
        if (!KeepHdrOption.IsEnabled) HdrCombo.SelectedIndex = 1;
        TelecineOption.IsEnabled = _workspace.CanRecoverTelecine;
        FieldCombo.ToolTip = media.Diagnosis switch
        {
            FieldDiagnosis.TopFirst => "Sampled picture · top field first",
            FieldDiagnosis.BottomFirst => "Sampled picture · bottom field first",
            FieldDiagnosis.Progressive => "Sampled picture · progressive",
            FieldDiagnosis.Telecine => "Sampled picture · 3:2 telecine. Select Recover 23.976 FPS to restore the film cadence.",
            _ when RestorationEngine.IsInterlaced(media) => "Sampling was inconclusive. Automatic uses the track's interlace flags.",
            _ => "Sampling was inconclusive. Select a field order if you see combing in the preview."
        };
        _ready = true;
        UpdateMethods();
    }

    internal void ShowHardwareAdvice(HardwareProfile? profile)
    {
        var mode = SelectedMethod?.Mode;
        var relevant = !_workspace.CropOnly && !_workspace.LoudnessOnly && mode is { } selected &&
            !RestorationTools.IsAudio(selected) && (DoubleFpsCheck.IsChecked == true || selected is not (RestorationMode.Lanczos or RestorationMode.Clean));
        HardwareAdvice.Visibility = Show(relevant);
        if (!relevant) return;
        var target = ReadOptions().TargetHeight;
        var height = mode == RestorationMode.Rife ? _media.Height : Math.Max(_media.Height, target);
        var width = mode == RestorationMode.Rife ? _media.Width : Math.Max(_media.Width, height * 16 / 9);
        var limit = profile?.RecommendConcurrency(width, height, heavy: true) ?? 1;
        HardwareAdvice.Text = profile?.FreeVramMiB is null ? $"Queue limit · {limit} (VRAM unknown)" : $"Suggested queue limit · {limit}";
        HardwareAdvice.ToolTip = "Change the limit in Queue or Settings. Test a short sample before running heavy jobs.";
    }

    private MethodOption? SelectedMethod => ModeCombo.SelectedItem as MethodOption;
    private RestorationOptions ReadOptions() => new(
        Mode: SelectedMethod?.Mode ?? RestorationMode.Lanczos,
        TargetHeight: SizeCombo.SelectedIndex switch { 0 => 720, 2 => 2160, _ => 1080 },
        Track: (TrackCombo.SelectedItem as RestorationAudio)?.Position ?? -1,
        Denoise: NoiseCombo.SelectedIndex switch { 0 => -1, 2 => 3, _ => 0 },
        DoubleFps: DoubleFpsCheck.IsChecked == true,
        DnnDevice: DnnDeviceCombo.SelectedIndex switch
        {
            1 => DnnDevice.DirectMl, 2 => DnnDevice.OpenVino, 3 => DnnDevice.OnnxCpu, _ => DnnDevice.Automatic
        },
        Deinterlace: DeinterlaceCombo.SelectedIndex == 1 ? DeinterlaceMode.KeepFrameRate : DeinterlaceMode.Automatic,
        KeepHdr: HdrCombo.SelectedIndex == 0,
        Cleanup: (CleanupMode)CleanupCombo.SelectedIndex,
        Encoder: EncoderCombo.SelectedIndex == 0 ? RestorationEncoder.Automatic : RestorationEncoder.Software,
        Codec: CodecCombo.SelectedIndex == 1 ? RestorationCodec.Hevc : RestorationCodec.H264,
        Fields: (FieldTreatment)FieldCombo.SelectedIndex,
        PreCleanup: (PreCleanupMode)PreCleanupCombo.SelectedIndex,
        ApplyDetectedCrop: ApplyCropCheck.IsChecked == true,
        LoudnessTrack: LoudnessTrack);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void Options_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready && !_changingMethods) UpdateOptions();
    }

    private void Group_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        UpdateMethods();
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
        ContentOptions.Visibility = Show(!audio && !_workspace.CropOnly);
        ApplyGoal();
    }

    private void ApplyGoal()
    {
        var goal = (GoalCombo.SelectedItem as GoalOption)?.Goal ?? Goal.Manual;
        var (mode, recommendation) = _workspace.Recommend(goal, ContentCombo.SelectedIndex == 1,
            _workspace.CanKeepHdr && HdrCombo.SelectedIndex == 0, RestorationTools.Find(RestorationMode.Dnn) is not null);
        _recommendation = recommendation;
        _changingMethods = true;
        if (mode.HasValue)
            ModeCombo.SelectedItem = ModeCombo.Items.Cast<MethodOption>().First(option => option.Mode == mode.Value);
        _changingMethods = false;
        MethodOptions.Visibility = mode.HasValue ? Visibility.Collapsed : Visibility.Visible;
        GuideTitle.Visibility = mode.HasValue ? Visibility.Visible : Visibility.Collapsed;
        UpdateOptions();
    }

    private void UpdateOptions()
    {
        if (_workspace.LoudnessOnly)
        {
            foreach (UIElement field in Fields.Children)
                field.Visibility = Show(field == LoudnessOptions);
            LoudnessHint.Visibility = Visibility.Visible;
            LoudnessHint.Text = _media.Audio.Count > 0
                ? "EBU R128 · −23 LUFS · selected audio encoded as FLAC. The other streams are copied to MKV."
                : "This file has no audio tracks.";
            SetCanRun(_workspace.HasLoudnessTrack(LoudnessTrack));
            return;
        }

        var options = ReadOptions();
        var mode = _workspace.CropOnly ? RestorationMode.Lanczos : options.Mode;
        var state = _workspace.Evaluate(options, RestorationTools.Find(RestorationMode.Dnn) is not null);
        SampleTitle.Text = state.Audio ? "Audio preview" : "Side by side · up to 20 s";
        SampleButton.Content = state.Audio ? "Preview audio" : "Preview & compare";
        SampleTime.IsEnabled = _job is null;
        UpdateSampleRange();
        AdvancedPicture.Header = state.Audio ? "Output codec" : "Picture and encoding";
        VideoOptions.Visibility = Show(!state.Audio && !state.FixedSize);
        CleanupOptions.Visibility = Show(mode == RestorationMode.Clean);
        PreCleanupOptions.Visibility = Show(state.ShowPreCleanup);
        DeinterlaceOptions.Visibility = Show(state.Interlaced);
        HdrOptions.Visibility = Show(!state.Audio && _workspace.CanChooseHdr);
        FieldOptions.Visibility = EncoderOptions.Visibility = CropOptions.Visibility = Show(!state.Audio);
        CodecOptions.Visibility = Show(!state.PreserveHdr);
        NoiseOptions.Visibility = Show(mode == RestorationMode.Cugan);
        DnnOptions.Visibility = Show(mode == RestorationMode.Dnn);
        AudioOptions.Visibility = Show(state.Audio);
        LoudnessOptions.Visibility = Show(!state.Audio && _workspace.HasAudio);
        DoubleFpsCheck.Visibility = Show(state.ShowDoubleFps);
        DetectCropButton.IsEnabled = state.CanDetectCrop;
        ApplyCropCheck.IsEnabled = _workspace.DetectedCrop.HasValue;
        if (!state.CanDetectCrop && !state.Audio)
            CropHint.Text = "Requires an unrotated video of at least 3 s.";
        var dimensions = state.OutputSummary.Length > 0 ? state.OutputSummary : state.Error;
        if (state.FixedSize) InterpolationText.Text = dimensions;
        else DimensionsText.Text = dimensions;
        DimensionsText.Visibility = Show(!state.Audio && !state.FixedSize && state.CanRun);
        InterpolationText.Visibility = Show(state.FixedSize && !_workspace.CropOnly);
        StatusText.Text = state.Error ?? "";
        if (_recommendation is not null)
            GuideTitle.Text = state.CanRun ? $"Recommended · {SelectedMethod?.Name}" : SelectedMethod?.Name;
        if (_workspace.CropOnly) GuideTitle.Visibility = Visibility.Collapsed;
        var available = RestorationTools.Find(mode) is not null ||
            (mode == RestorationMode.Rife && RestorationTools.FindRifeStream() is not null);
        DescriptionText.Text = _workspace.CropOnly ? "Review the crop before converting." :
            !state.Audio && _workspace.StartOnAudio ? "Picture restoration supports SDR and verified HDR10." :
            _workspace.DescribeMethod(mode, _recommendation, available);
        SetCanRun(state.CanRun);
    }

    private CancellationTokenSource? _sampleFrame;

    private void UpdateSampleRange()
    {
        var start = SampleSlider.Value;
        var end = Math.Min(start + 20, _media.Duration);
        SampleRange.Text = $"{StudioWorkspace.Duration(TimeSpan.FromSeconds(start))} – {StudioWorkspace.Duration(TimeSpan.FromSeconds(end))}";
    }

    private void PreviewPositionChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateSampleRange();
        RefreshSampleFrame();
    }

    private async void RefreshSampleFrame()
    {
        _sampleFrame?.Cancel();
        SampleFrame.Source = null;
        if (!IsLoaded || _workspace.LoudnessOnly || IsWorking) return;
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        _sampleFrame = request;
        var position = SampleSlider.Value;
        try
        {
            await Task.Delay(180, request.Token);
            var bytes = await Task.Run(() => _engine.ReadSplitFrameAsync(_source, position, request.Token), request.Token);
            if (request.IsCancellationRequested || bytes.Length == 0) return;
            using var stream = new MemoryStream(bytes);
            SampleFrame.Source = System.Windows.Media.Imaging.BitmapFrame.Create(stream,
                System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or InvalidOperationException or
            System.ComponentModel.Win32Exception or FormatException or NotSupportedException or UnauthorizedAccessException)
        {
            // Reference frames are optional.
        }
        finally { if (_sampleFrame == request) _sampleFrame = null; }
    }

    private async void Sample_Click(object sender, RoutedEventArgs e)
    {
        if (!SampleButton.IsEnabled) return;
        _sampleFrame?.Cancel();
        var previous = _sampleRequest;
        await RunAsync(SampleSlider.Value);
        if (IsLoaded && _sampleRequest != null && !ReferenceEquals(previous, _sampleRequest) && CompareButton.IsVisible)
            Compare_Click(sender, e);
    }

    internal void Enqueue()
    {
        if (_job is not null || QueueRequested is null) return;
        var state = _workspace.LoudnessOnly ? null :
            _workspace.Evaluate(ReadOptions(), RestorationTools.Find(RestorationMode.Dnn) is not null);
        if (_workspace.LoudnessOnly ? !_workspace.HasLoudnessTrack(LoudnessTrack) : state?.Request is null) return;
        QueueRequested(state?.Request, LoudnessTrack);
    }

    private void Presets_Click(object sender, RoutedEventArgs e)
    {
        if (_job is not null) return;
        WorkflowRequested?.Invoke(() =>
        {
            if (_workspace.LoudnessOnly)
                return _workspace.HasLoudnessTrack(LoudnessTrack)
                    ? new WorkflowPreset(Guid.Empty, "", "", JobKind.Loudness, AudioTrack: LoudnessTrack) : null;
            var options = ReadOptions();
            var state = _workspace.Evaluate(options, RestorationTools.Find(RestorationMode.Dnn) is not null);
            if (state.Request is not { } request) return null;
            return new WorkflowPreset(Guid.Empty, "", "", JobKind.Restoration, options with
            {
                Mode = request.Mode,
                PreCleanup = request.PreCleanup,
                DoubleFps = request.DoubleFps,
                ApplyDetectedCrop = request.Crop is not null
            }, CropOnly: _workspace.CropOnly);
        });
    }

    private async Task RunAsync(double? sample)
    {
        if (_job is not null) return;
        var loudness = LoudnessTrack;
        var state = _workspace.LoudnessOnly ? null :
            _workspace.Evaluate(ReadOptions(), RestorationTools.Find(RestorationMode.Dnn) is not null, sample);
        var request = state?.Request;
        if (_workspace.LoudnessOnly ? !_workspace.HasLoudnessTrack(loudness) : request is null)
        {
            StatusText.Text = state?.Error ?? "Select an available audio track.";
            return;
        }
        if (TryReserveForeground?.Invoke() == false)
        {
            StatusText.Text = "Wait for active queue jobs to finish before starting this task.";
            return;
        }
        using var job = new CancellationTokenSource();
        _job = job;
        SampleTime.IsEnabled = false;
        ForegroundChanged?.Invoke(true);
        Options.IsEnabled = PresetsButton.IsEnabled = false;
        SetCanRun(false);
        OpenButton.Visibility = Visibility.Collapsed;
        CompareButton.Visibility = Visibility.Collapsed;
        _comparison = null;
        _sampleRequest = null;
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.IsIndeterminate = true;
        StatusText.Text = "Preparing restoration…";
        var timer = Stopwatch.StartNew();
        var metrics = sample.HasValue && state is { Audio: false } ? new RestorationMetrics() : null;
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
            if (StatusText.Text != update.Status)
            {
                StatusText.Text = update.Status;
                ActivityReported?.Invoke(update.Status);
            }
            ProgressBar.IsIndeterminate = update.Percent is null;
            ProgressBar.Value = update.Percent ?? 0;
        });
        string status;
        try
        {
            _result = _workspace.LoudnessOnly
                ? await _engine.NormalizeAudioAsync(_source, loudness!.Value, progress, job.Token)
                : await _engine.RestoreAsync(request!, _media, progress, job.Token, metrics);
            OpenButton.Visibility = Visibility.Visible;
            if (sample.HasValue && state is { Audio: false })
            {
                _sampleRequest = request;
                CompareButton.Visibility = Visibility.Visible;
            }
            status = sample.HasValue
                ? $"Sample ready in {Math.Max(1, Math.Round(timer.Elapsed.TotalSeconds))} s. {(state is { Audio: true } ? "Switch audio tracks in your player to compare." : "Original on the left · restored on the right.")}"
                : $"Saved beside the original: {Path.GetFileName(_result)}";
            if (encoder is not null) backends.Add(encoder);
            if (metrics?.SampleTiming() is { } timing)
                status += _estimates.Add(request!, string.Join("|", backends.Order(StringComparer.Ordinal)), timing, _media.Duration);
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
            ForegroundChanged?.Invoke(false);
            Options.IsEnabled = PresetsButton.IsEnabled = true;
            ProgressBar.Visibility = Visibility.Collapsed;
            UpdateOptions();
        }
        StatusText.Text = status;
        ActivityReported?.Invoke(status);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_result is null) return;
        try { Process.Start(new ProcessStartInfo(_result) { UseShellExecute = true }); }
        catch (Exception ex) { StatusText.Text = $"{_result}\n{ex.Message}"; }
    }

    private async void Compare_Click(object sender, RoutedEventArgs e)
    {
        if (_job is not null || _sampleRequest is null || _result is null) return;
        if (TryReserveForeground?.Invoke() == false)
        {
            StatusText.Text = "Wait for active queue jobs to finish before starting this task.";
            return;
        }
        using var job = new CancellationTokenSource();
        _job = job;
        SampleTime.IsEnabled = false;
        Options.IsEnabled = PresetsButton.IsEnabled = OpenButton.IsEnabled = CompareButton.IsEnabled = false;
        ForegroundChanged?.Invoke(true);
        SetCanRun(false);
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.IsIndeterminate = true;
        var status = StatusText.Text;
        try
        {
            StatusText.Text = "Preparing side-by-side comparison…";
            if (_comparison is null || !File.Exists(_comparison))
                _comparison = await _engine.CompareSampleAsync(_sampleRequest, _media, _result, job.Token);
            job.Token.ThrowIfCancellationRequested();
            new ComparisonWindow(_comparison) { Owner = Window.GetWindow(this) }.ShowDialog();
        }
        catch (Exception) when (job.IsCancellationRequested) { status = "Comparison cancelled."; }
        catch (Exception ex) { status = ex.Message; }
        finally
        {
            _job = null;
            ForegroundChanged?.Invoke(false);
            Options.IsEnabled = PresetsButton.IsEnabled = OpenButton.IsEnabled = CompareButton.IsEnabled = true;
            ProgressBar.Visibility = Visibility.Collapsed;
            UpdateOptions();
            StatusText.Text = status;
        }
    }

}
