using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class ConversionEditor : UserControl
{
    private ConversionScope _scope = ConversionScope.FromFiles([]);
    private bool _updatingScope;
    internal Action? OptionsChanged { get; set; }
    internal Action? PreviewRequested { get; set; }
    internal Action<Func<WorkflowPreset?>>? WorkflowRequested { get; set; }

    internal string? SelectedAction => (ActionCombo.SelectedItem as ComboBoxItem)?.Tag as string;
    internal string ConversionType => string.IsNullOrEmpty(SelectedAction) ? "RECOMMENDED" : SelectedAction;
    internal string DolbyQuality => (DolbyQualityCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "18";
    internal bool CreatesSceneChapters => SelectedAction == "SCENE_CHAPTERS";
    internal bool IsSpecialized => SelectedAction is "CROP_BARS" or "NORMALIZE_R128";

    public ConversionEditor() => InitializeComponent();

    internal void UpdateScope(ConversionScope scope)
    {
        if (scope == _scope) return;
        _scope = scope;
        _updatingScope = true;
        var selection = SelectedAction;
        if (!scope.Offers(selection)) selection = "";
        foreach (ComboBoxItem item in ActionCombo.Items)
        {
            var type = item.Tag as string;
            item.Visibility = scope.Offers(type) ? Visibility.Visible : Visibility.Collapsed;
            if (type == selection) ActionCombo.SelectedItem = item;
        }
        _updatingScope = false;
        RenderAction();
    }

    private void ActionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingScope || !IsInitialized) return;
        RenderAction();
        OptionsChanged?.Invoke();
    }

    private void RenderAction()
    {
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
        PresetsButton.IsEnabled = canUsePresets;
        if (!canUsePresets && IsEnabled) PresetsButton.Visibility = Visibility.Collapsed;
        PreviewButton.ToolTip = recommendation ?? _scope.Describe(SelectedAction).Description;
    }

    private void Preview_Click(object sender, RoutedEventArgs e) => PreviewRequested?.Invoke();

    private void Presets_Click(object sender, RoutedEventArgs e) => WorkflowRequested?.Invoke(() =>
        new WorkflowPreset(Guid.Empty, "", "", JobKind.Conversion, Conversion: ConversionType, Quality: DolbyQuality));
}
