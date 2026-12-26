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

    public ConversionEditor() => InitializeComponent();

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
        if (MoreFixes.IsChecked == true) ActionCombo.IsDropDownOpen = true;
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
        ActionCombo.ToolTip = state.Description;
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
