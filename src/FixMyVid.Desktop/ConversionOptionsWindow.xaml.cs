using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class ConversionOptionsWindow : Window
{
    private readonly ConversionScope _scope;

    public string? ConversionType { get; private set; }
    public bool PreviewOnly { get; private set; }
    public string DolbyQuality => (DolbyQualityCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "18";
    private string? SelectedAction => (ActionCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();

    public ConversionOptionsWindow(bool hdr10Selection = false, bool containsHdr = false, int hdrCount = 1, int totalCount = 1, int dvCount = 0)
        : this(new ConversionScope(hdr10Selection ? hdrCount : 0, totalCount, dvCount, containsHdr)) { }

    internal ConversionOptionsWindow(ConversionScope scope)
    {
        _scope = scope;
        InitializeComponent();
        foreach (ComboBoxItem item in ActionCombo.Items)
        {
            var type = item.Tag?.ToString();
            item.Visibility = _scope.Offers(type) ? Visibility.Visible : Visibility.Collapsed;
            if (type == _scope.DefaultAction) ActionCombo.SelectedItem = item;
        }
        RenderAction();
    }

    private void ActionChanged(object sender, SelectionChangedEventArgs e) => RenderAction();

    private void RenderAction()
    {
        if (ActionDescription is null) return;
        var state = _scope.Describe(SelectedAction);
        if (PreviewButton is not null) PreviewButton.IsEnabled = state.Available && state.CanPreview;
        if (ContinueButton is not null)
        {
            ContinueButton.IsEnabled = state.Available;
            ContinueButton.Content = state.ActionLabel;
        }
        if (DolbyQualityPanel is not null) DolbyQualityPanel.Visibility = state.ShowDolbyQuality ? Visibility.Visible : Visibility.Collapsed;
        if (ScopeText is not null) ScopeText.Text = state.Scope;
        ActionDescription.Text = state.Description;
    }

    private void Continue_Click(object sender, RoutedEventArgs e) => Accept(preview: false);
    private void Preview_Click(object sender, RoutedEventArgs e) => Accept(preview: true);

    private void Accept(bool preview)
    {
        var state = _scope.Describe(SelectedAction);
        if (!state.Available || (preview && !state.CanPreview)) return;
        ConversionType = SelectedAction;
        PreviewOnly = preview;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
