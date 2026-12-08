using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace FixMyVid.Next;

public partial class WorkflowPanel : StudioToolPanel
{
    private AutomationCatalog _catalog;
    private readonly Action<AutomationCatalog> _save;
    private readonly Func<WorkflowPreset?>? _capture;
    private readonly Func<WorkflowPreset, bool>? _apply;
    private Guid? _editingRule;

    internal WorkflowPanel(AutomationCatalog catalog, Action<AutomationCatalog> save,
        Func<WorkflowPreset?>? capture, Func<WorkflowPreset, bool>? apply)
    {
        _catalog = catalog;
        _save = save;
        _capture = capture;
        _apply = apply;
        InitializeComponent();
        SavePresetControls.Visibility = capture is null ? Visibility.Collapsed : Visibility.Visible;
        ApplyButton.Visibility = apply is null ? Visibility.Collapsed : Visibility.Visible;
        Refresh(null, null);
    }

    private void Refresh(Guid? preset, Guid? rule)
    {
        Presets.ItemsSource = RulePreset.ItemsSource = _catalog.Presets;
        Rules.ItemsSource = _catalog.Rules;
        Presets.SelectedItem = _catalog.Presets.FirstOrDefault(item => item.Id == preset);
        Rules.SelectedItem = _catalog.Rules.FirstOrDefault(item => item.Id == rule);
    }

    private void SetCatalog(AutomationCatalog next, Guid? preset = null, Guid? rule = null)
    {
        _save(next);
        _catalog = next;
        Refresh(preset, rule);
        Status.Text = "Saved";
    }

    private void Edit(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or
            InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException) { Status.Text = ex.Message; }
    }

    private void Preset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (PresetDescription is null) return;
        PresetDescription.Text = Presets.SelectedItem is WorkflowPreset preset
            ? $"{preset.Kind} · {preset.Description}" : "";
        ApplyButton.IsEnabled = Presets.SelectedItem is WorkflowPreset;
    }

    private void SavePreset_Click(object sender, RoutedEventArgs e) => Edit(() =>
    {
        var draft = _capture?.Invoke() ?? throw new InvalidOperationException("Choose valid settings first.");
        var preset = draft with { Id = Guid.NewGuid(), Name = PresetName.Text.Trim(), Description = Description.Text.Trim() };
        SetCatalog(_catalog with { Presets = [.. _catalog.Presets, preset] }, preset.Id);
    });

    private void Import_Click(object sender, RoutedEventArgs e) => Edit(() =>
    {
        var picker = new OpenFileDialog { Filter = "Fix My Vid preset (*.json)|*.json" };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        var preset = AutomationStore.Import(picker.FileName);
        SetCatalog(_catalog with { Presets = [.. _catalog.Presets, preset] }, preset.Id);
    });

    private void Export_Click(object sender, RoutedEventArgs e) => Edit(() =>
    {
        if (Presets.SelectedItem is not WorkflowPreset preset) return;
        var picker = new SaveFileDialog { Filter = "Fix My Vid preset (*.json)|*.json", FileName = "fixmyvid-preset.json" };
        if (picker.ShowDialog(Window.GetWindow(this)) == true) AutomationStore.Export(picker.FileName, preset);
    });

    private void RemovePreset_Click(object sender, RoutedEventArgs e) => Edit(() =>
    {
        if (Presets.SelectedItem is not WorkflowPreset preset) return;
        if (_catalog.Rules.Any(rule => rule.PresetId == preset.Id))
            throw new InvalidOperationException("Remove or change the watch rules using this preset first.");
        SetCatalog(_catalog with { Presets = _catalog.Presets.Where(item => item.Id != preset.Id).ToArray() });
    });

    internal bool Applied { get; private set; }
    private void Apply_Click(object sender, RoutedEventArgs e) => Edit(() =>
    {
        if (Presets.SelectedItem is WorkflowPreset preset && _apply?.Invoke(preset) == true)
        {
            Applied = true;
            Complete(true);
        }
    });

    private void Rule_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Rules.SelectedItem is not WatchRule rule || Input is null) return;
        _editingRule = rule.Id;
        Input.Text = rule.Input;
        Output.Text = rule.Output;
        Extensions.Text = rule.Extensions;
        Recursive.IsChecked = rule.Recursive;
        RulePreset.SelectedItem = _catalog.Presets.FirstOrDefault(preset => preset.Id == rule.PresetId);
    }

    private void NewRule_Click(object sender, RoutedEventArgs e)
    {
        _editingRule = null;
        Rules.SelectedItem = null;
        Input.Clear();
        Output.Clear();
        Extensions.Text = "mkv, mp4, avi";
        Recursive.IsChecked = false;
        RulePreset.SelectedItem = Presets.SelectedItem;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog();
        if (picker.ShowDialog(Window.GetWindow(this)) == true)
            (sender is Button { Tag: "Input" } ? Input : Output).Text = picker.FolderName;
    }

    private void SaveRule_Click(object sender, RoutedEventArgs e) => Edit(() =>
    {
        if (RulePreset.SelectedItem is not WorkflowPreset preset) throw new InvalidOperationException("Choose a preset.");
        var input = Input.Text.Trim();
        var output = Output.Text.Trim();
        if (!Directory.Exists(input) || !Directory.Exists(output)) throw new InvalidOperationException("Choose two existing folders.");
        var rule = new WatchRule(_editingRule ?? Guid.NewGuid(), Path.TrimEndingDirectorySeparator(Path.GetFullPath(input)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(output)), Extensions.Text, preset.Id, Recursive.IsChecked == true);
        SetRule(rule);
    });

    private void SetRule(WatchRule rule) =>
        SetCatalog(_catalog with { Rules = [.. _catalog.Rules.Where(item => item.Id != rule.Id), rule] }, rule: rule.Id);

    private void ToggleRule_Click(object sender, RoutedEventArgs e) => Edit(() =>
    {
        if (Rules.SelectedItem is WatchRule rule) SetRule(rule with { Enabled = !rule.Enabled });
    });

    private void RemoveRule_Click(object sender, RoutedEventArgs e) => Edit(() =>
    {
        if (Rules.SelectedItem is WatchRule rule)
        {
            SetCatalog(_catalog with { Rules = _catalog.Rules.Where(item => item.Id != rule.Id).ToArray() });
            NewRule_Click(sender, e);
        }
    });

    private void Close_Click(object sender, RoutedEventArgs e) => Complete(false);
}
