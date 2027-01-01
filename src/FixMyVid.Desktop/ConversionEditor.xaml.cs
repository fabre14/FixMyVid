using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class ConversionEditor : UserControl
{
    private ConversionScope _scope = ConversionScope.FromFiles([]);
    private bool _updatingScope;
    private bool _scopeDirty = true;
    internal Action? OptionsChanged { get; set; }
    internal Action? PreviewRequested { get; set; }
    internal Action<Func<WorkflowPreset?>>? WorkflowRequested { get; set; }

    internal string? SelectedAction => (ActionCombo.SelectedItem as ComboBoxItem)?.Tag as string;
    internal string ConversionType => string.IsNullOrEmpty(SelectedAction) ? "RECOMMENDED" : SelectedAction;
    internal string DolbyQuality => (DolbyQualityCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "18";
    internal bool CreatesSceneChapters => SelectedAction == "SCENE_CHAPTERS";
    internal bool IsSpecialized => SelectedAction is "CROP_BARS" or "NORMALIZE_R128";

    private readonly Dictionary<ComboBoxItem, Button> choices = new();
    public ConversionEditor()
    {
        InitializeComponent();
        var groups = ActionCombo.Items.Cast<ComboBoxItem>().GroupBy(i => (i.Tag as string) switch
        {
            "" or "REMUX_CONTAINER" => "Quick",
            "AUDIO" or "NORMALIZE_R128" => "Audio",
            "CROP_BARS" or "SCENE_CHAPTERS" => "Tools",
            _ => "Video"
        });
        foreach (var group in groups)
        {
            var row = new DockPanel();
            row.Children.Add(new TextBlock { Text = group.Key, Width = 62, VerticalAlignment = VerticalAlignment.Center });
            var panel = new WrapPanel();
            row.Children.Add(panel);
            foreach (var item in group)
            {
                var button = new Button
                {
                    Content = (item.Tag as string) switch
                    {
                        "" => "Recommended",
                        "REMUX_CONTAINER" => "Copy to MKV",
                        "VIDEO" => "H.264 + AC-3",
                        "AUDIO" => "AC-3 5.1",
                        "NORMALIZE_R128" => "Two-pass R128",
                        "CROP_BARS" => "Crop bars",
                        "SCENE_CHAPTERS" => "Chapters",
                        "HDR10_SDR" => "SDR · H.264",
                        "HDR10_SDR_1080" => "SDR · 1080p",
                        "HDR10_SDR_HEVC" => "SDR · HEVC",
                        _ => item.Content
                    },
                    Tag = item.Tag,
                    Margin = new Thickness(0, 0, 5, 4),
                    ToolTip = item.Content
                };
                button.Click += (_, _) => ActionCombo.SelectedItem = item;
                choices[item] = button; panel.Children.Add(button);
            }
            FixChoices.Children.Add(row);
        }
        RenderAction();
    }

    private IReadOnlyList<AnalysisItem> _files = [];

    internal void SetFiles(IReadOnlyList<AnalysisItem> files)
    {
        if (!_files.SequenceEqual(files))
        {
            _files = files;
            _scopeDirty = true;
            _updatingScope = true;
            ActionCombo.SelectedIndex = 0;
            _updatingScope = false;
        }
        Normalize.IsChecked = files.Count > 0 && files.All(f => f.Extras?.Normalize == true);
        RemoveSubs.IsChecked = files.Count > 0 && files.All(f => f.Extras?.RemoveSubtitles == true);
        RenderAction();
    }

    private void Extra_Click(object sender, RoutedEventArgs e)
    {
        foreach (var file in _files)
        {
            var normalize = sender == Normalize ? Normalize.IsChecked == true : file.Extras?.Normalize == true;
            var remove = sender == RemoveSubs ? RemoveSubs.IsChecked == true : file.Extras?.RemoveSubtitles == true;
            file.Extras = normalize || remove ? new(normalize, remove) : null;
        }
        OptionsChanged?.Invoke();
    }

    internal void UpdateScope(ConversionScope scope)
    {
        if (!_scopeDirty && scope == _scope) return;
        _scopeDirty = false;
        _scope = scope;
        _updatingScope = true;
        var selection = SelectedAction;
        bool Visible(string? type) => scope.Offers(type) &&
            (MoreFixes.IsChecked == true || _files.Count == 0 || type switch
            {
                "NORMALIZE_R128" or "SCENE_CHAPTERS" or "CROP_BARS" => false,
                "VIDEO" => _files.Any(f => f.SelectedConversionType is "VIDEO" or "VIDEO_NO_SUBS"),
                "AUDIO" => _files.Any(f => f.SelectedConversionType is "AUDIO" or "AUDIO_SUBS"),
                _ => true
            });
        if (!Visible(selection)) selection = "";
        foreach (ComboBoxItem item in ActionCombo.Items)
        {
            var type = item.Tag as string;
            item.Visibility = Visible(type) ? Visibility.Visible : Visibility.Collapsed;
            if (type == selection) ActionCombo.SelectedItem = item;
        }
        _updatingScope = false;
        RenderAction();
    }

    private void More_Click(object sender, RoutedEventArgs e)
    {
        _scopeDirty = true;
        UpdateScope(_scope);
        OptionsChanged?.Invoke();

    }

    private void ActionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingScope || !IsInitialized) return;
        RenderAction();
        OptionsChanged?.Invoke();
    }

    private void RenderAction()
    {
        ExtrasPanel.Visibility = IsSpecialized || CreatesSceneChapters ? Visibility.Collapsed : Visibility.Visible;
        Normalize.Visibility = _scope.AllHaveAudio ? Visibility.Visible : Visibility.Collapsed;
        RemoveSubs.Visibility = _scope.AllHaveSubtitles ? Visibility.Visible : Visibility.Collapsed;
        var state = _scope.Describe(SelectedAction);
        DolbyQualityPanel.Visibility = state.ShowDolbyQuality ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (item, button) in choices)
        {
            button.Visibility = item.Visibility;
            if (item.Tag as string == "VIDEO") button.Content = _scope.AllHaveAudio ? "H.264 + AC-3" : "H.264";
            button.SetResourceReference(StyleProperty, item == ActionCombo.SelectedItem ? "PrimaryButton" : "SecondaryButton");
        }
        foreach (DockPanel row in FixChoices.Children)
            row.Visibility = ((WrapPanel)row.Children[1]).Children.Cast<Button>().Any(b => b.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
        FixSummary.Text = SelectedAction switch
        {
            "" => "",
            "AUDIO" => "Copy video · encode retained audio to AC-3.",
            "VIDEO" => "Re-encode SDR video to H.264 and retained audio to AC-3.",
            _ => state.Description
        };
        FixSummary.Visibility = FixSummary.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void UpdateAvailability(bool canPreview, bool canUsePresets, string? recommendation)
    {
        var standard = IsSpecialized ? Visibility.Collapsed : Visibility.Visible;
        EditorHeading.Visibility = standard;
        PreviewButton.Visibility = PresetsButton.Visibility = CreatesSceneChapters ? Visibility.Collapsed : standard;
        PreviewButton.IsEnabled = canPreview;
        PresetsButton.IsEnabled = canUsePresets && !_files.Any(f => f.Extras != null || f.PendingTracks != null);
        PresetsButton.ToolTip = PresetsButton.IsEnabled ? "Save the current conversion for reuse" : "Per-file edits apply to this job only.";
        if (!canUsePresets && IsEnabled) PresetsButton.Visibility = Visibility.Collapsed;
        PreviewButton.ToolTip = recommendation ?? _scope.Describe(SelectedAction).Description;
    }

    private void Preview_Click(object sender, RoutedEventArgs e) => PreviewRequested?.Invoke();

    private void Presets_Click(object sender, RoutedEventArgs e) => WorkflowRequested?.Invoke(() =>
        new WorkflowPreset(Guid.Empty, "", "", JobKind.Conversion, Conversion: ConversionType, Quality: DolbyQuality));
}
