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
    internal bool ScenesOnly => SourceMode.SelectedIndex == 1;
    internal WorkflowPreset? SelectedPreset => (Pipeline.SelectedItem as SegmentPipeline)?.Preset;
    internal MediaSegment[] Selection => _rows.Where(row => row.Selected).Select(row => row.Range).ToArray();
    private bool _batchSelection;
    private SegmentRow[] _rows = [];

    internal SegmentEditor(string source, IReadOnlyList<WorkflowPreset> presets)
    {
        Source = source;
        InitializeComponent();
        SourceLabel.Text = Path.GetFileName(source);
        Pipeline.ItemsSource = new[] { new SegmentPipeline("Copy streams", null) }
            .Concat(presets.Select(preset => new SegmentPipeline($"Queue · {preset.Name}", preset))).ToArray();
        Pipeline.SelectedIndex = 0;
        SetSegments([]);
    }

    internal void SetSegments(MediaSegment[] ranges)
    {
        _rows = ranges.Select(range => new SegmentRow(range, Source)).ToArray();
        foreach (var row in _rows) row.PropertyChanged += (_, _) => { if (!_batchSelection) UpdateSelection(); };
        Segments.ItemsSource = _rows;
        UpdateSelection();
    }

    internal void Report(string text) => Status.Text = text;

    private void UpdateSelection()
    {
        var selected = Selection;
        SelectionSummary.Text = $"{selected.Length} selected · {TimeSpan.FromSeconds(selected.Sum(item => item.Duration)):hh\\:mm\\:ss}";
        Changed?.Invoke();
    }

    private void Analyze_Click(object sender, RoutedEventArgs e) => AnalyzeRequested?.Invoke();
    private void SourceMode_Changed(object sender, SelectionChangedEventArgs e) => AnalyzeRequested?.Invoke();
    private void Pipeline_Changed(object sender, SelectionChangedEventArgs e) => Changed?.Invoke();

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
        private static string Format(double value) => TimeSpan.FromSeconds(value).ToString(@"hh\:mm\:ss\.fff");
    }
}
