using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class SegmentEditor : UserControl
{
    internal string Source { get; }
    internal event Action? Changed;
    internal Action? AnalyzeRequested { get; set; }
    internal Action? ModeRequested { get; set; }
    internal bool Manual => ManualMode.IsChecked == true;
    internal bool HasDuration => _duration > 0;
    internal bool HasSceneResults { get; private set; }
    private double _duration;
    private bool _syncRange;
    internal bool ScenesOnly => SourceMode.SelectedIndex == 1;
    internal WorkflowPreset? SelectedPreset => Manual ? null : (Pipeline.SelectedItem as SegmentPipeline)?.Preset;
    internal MediaSegment[] Selection => _rows.Where(row => row.Selected).Select(row => row.Range).ToArray();
    internal MediaSegment[] ExportSelection => Manual
        ? TryRange(out var range) ? [range] : []
        : Selection;

    internal void SetDuration(double duration)
    {
        if (!double.IsFinite(duration) || duration <= 0 || duration >= TimeSpan.MaxValue.TotalSeconds)
            throw new InvalidOperationException("The video needs a known duration.");
        _duration = duration;
        _syncRange = true;
        InSlider.Maximum = OutSlider.Maximum = duration;
        Strip.Attach(InSlider, OutSlider, FrameRequested);
        InSlider.Value = 0;
        OutSlider.Value = duration;
        InTime.Text = FormatRange(0);
        OutTime.Text = FormatRange(duration);
        _syncRange = false;
        RefreshRange();
        RefreshCurrentFrame();
    }

    private static string FormatRange(double seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return $"{StudioWorkspace.Duration(time)}.{time.Milliseconds:000}";
    }

    private static bool ReadTime(string text, out TimeSpan time)
    {
        time = default;
        var match = System.Text.RegularExpressions.Regex.Match(text.Trim(),
            @"^([0-9]{2,6}):([0-5][0-9]):([0-5][0-9])(?:\.([0-9]{1,3}))?$");
        if (!match.Success) return false;
        var hours = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var minutes = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        var seconds = int.Parse(match.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
        var milliseconds = int.Parse(match.Groups[4].Value.PadRight(3, '0'), System.Globalization.CultureInfo.InvariantCulture);
        time = TimeSpan.FromMilliseconds(((long)hours * 3600 + minutes * 60 + seconds) * 1000 + milliseconds);
        return true;
    }

    private bool TryRange(out MediaSegment range)
    {
        range = null!;
        if (!HasDuration || !ReadTime(InTime.Text, out var start) || !ReadTime(OutTime.Text, out var end) ||
            start < TimeSpan.Zero || end <= start || end.TotalSeconds > _duration) return false;
        range = new MediaSegment(1, start.TotalSeconds, end.TotalSeconds, false, "Manual cut",
            Manual: true, Precise: CutEncoding.SelectedIndex == 1);
        return true;
    }

    private void RefreshRange()
    {
        RangeSummary.Text = !HasDuration ? "Reading source duration…" : TryRange(out var range)
            ? $"Duration {FormatRange(range.Duration)} · {range.FileName(Source)}" +
                (range.Precise ? " · Large lossless file. Subtitles and attachments are omitted."
                    : " · Starts at the first keyframe in range.")
            : "Enter In and Out as HH:MM:SS.mmm, within the video and in order.";
        Changed?.Invoke();
    }

    private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncRange || !HasDuration || RangeSummary is null) return;
        _syncRange = true;
        if (sender == InSlider) InTime.Text = FormatRange(e.NewValue);
        else OutTime.Text = FormatRange(e.NewValue);
        _syncRange = false;
        RefreshRange();
        RefreshCurrentFrameAfterEdit(sender == OutSlider);
    }

    private void Time_Changed(object sender, TextChangedEventArgs e)
    {
        if (_syncRange || !HasDuration || RangeSummary is null) return;
        if (sender is TextBox box && ReadTime(box.Text, out var time) && time.TotalSeconds <= _duration && time >= TimeSpan.Zero)
        {
            _syncRange = true;
            (box == InTime ? InSlider : OutSlider).Value = time.TotalSeconds;
            _syncRange = false;
        }
        RefreshRange();
        RefreshCurrentFrameAfterEdit(sender == OutTime);
    }

    private void RefreshCurrentFrameAfterEdit(bool isOut)
    {
        _previewOut = isOut;
        RefreshCurrentFrame();
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (ManualPanel is null || ScenePanel is null) return;
        ManualPanel.Visibility = Manual ? Visibility.Visible : Visibility.Collapsed;
        ScenePanel.Visibility = Manual ? Visibility.Collapsed : Visibility.Visible;
        Status.Text = "";
        Changed?.Invoke();
        RefreshCurrentFrame();
        ModeRequested?.Invoke();
    }
    private bool _batchSelection;
    private SegmentRow[] _rows = [];

    internal SegmentEditor(string source, IReadOnlyList<WorkflowPreset> presets)
    {
        Source = source;
        InitializeComponent();
        Loaded += (_, _) => RefreshCurrentFrame();
        Unloaded += (_, _) => { if (_preview is not null) _ = _preview.CancelAsync(); };
        IsEnabledChanged += (_, _) => RefreshCurrentFrame();
        ManualSource.Text = SourceLabel.Text = Path.GetFileName(source);
        RefreshRange();
        Pipeline.ItemsSource = new[] { new SegmentPipeline("Copy streams", null) }
            .Concat(presets.Select(preset => new SegmentPipeline($"Queue · {preset.Name}", preset))).ToArray();
        Pipeline.SelectedIndex = 0;
        SetSegments([]);
        HasSceneResults = false;
    }

    internal void SetSegments(MediaSegment[] ranges)
    {
        HasSceneResults = true;
        _rows = ranges.Select(range => new SegmentRow(range, Source)).ToArray();
        foreach (var row in _rows) row.PropertyChanged += (_, _) => { if (!_batchSelection) UpdateSelection(); };
        Segments.ItemsSource = _rows;
        UpdateSelection();
    }

    internal void Report(string text) => Status.Text = text;

    private void UpdateSelection()
    {
        var selected = Selection;
        SelectionSummary.Text = $"{selected.Length} selected · {StudioWorkspace.Duration(TimeSpan.FromSeconds(selected.Sum(item => item.Duration)))}";
        Changed?.Invoke();
    }

    private void Analyze_Click(object sender, RoutedEventArgs e) => AnalyzeRequested?.Invoke();
    private void SourceMode_Changed(object sender, SelectionChangedEventArgs e) => AnalyzeRequested?.Invoke();
    private void Pipeline_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (RangeSummary is not null) RefreshRange();
    }

    private void Selection_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string action }) return;
        UpdateMarkedSegments(action);
    }

    internal void UpdateMarkedSegments(string action)
    {
        _batchSelection = true;
        try
        {
            foreach (var row in _rows) row.Selected = action == "All" || (action == "Invert" && !row.Selected);
        }
        finally { _batchSelection = false; }
        UpdateSelection();
    }

    private sealed record SegmentPipeline(string Label, WorkflowPreset? Preset);

    private sealed class SegmentRow(MediaSegment range, string source) : INotifyPropertyChanged
    {
        private bool _selected;
        public event PropertyChangedEventHandler? PropertyChanged;
        public MediaSegment Range { get; } = range;
        public string Number => $"#{Range.Index:00}";
        public string Start => Format(Range.Start);
        public string End => Format(Range.End);
        public string Duration => Format(Range.Duration);
        public string FileName => Range.FileName(source);
        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                PropertyChanged?.Invoke(this, new(nameof(Selected)));
            }
        }
        private static string Format(double value) => FormatRange(value);
    }
}
