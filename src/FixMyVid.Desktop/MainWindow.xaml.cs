using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FixMyVid.Next;

public partial class MainWindow : Window
{
    private readonly List<AnalysisItem> _allResults = [];
    private readonly List<ProfileOption> _profiles = [];
    private bool _loadingProfileSelection;
    private bool _busy;
    private UiPreferences _preferences = LoadUiPreferences();
    private string? _selectedFolder;
    private string? _conversionCancelSignalPath;
    private string? _conversionProgressPath;
    private DateTimeOffset _conversionStartedAt;
    private readonly DispatcherTimer _conversionProgressTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private static string UiPreferencesPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FixMyVid", "ui-preferences.json");

    public MainWindow()
    {
        InitializeComponent();
        _conversionProgressTimer.Tick += ConversionProgressTimer_Tick;
        LoadProfiles();
        InitializeWorkspace();
        UpdateConversionAvailability();
        Closing += (_, e) =>
        {
            if (!_busy) return;
            e.Cancel = true;
            ActivityText.Text = "A task is still running. Cancel it or wait for it to finish before closing.";
        };
        Loaded += (_, _) => OpenQueue();
        Closed += (_, _) =>
        {
            _workspaceReady = false;
            _sourceInspection?.Cancel();
        };
        Closing += CloseQueue;
    }

    private void LoadProfiles()
    {
        try
        {
            var profilesFile = LocateLegacyFile("profiles.json");
            if (profilesFile is null) throw new FileNotFoundException();
            using var document = JsonDocument.Parse(File.ReadAllText(profilesFile));
            _profiles.AddRange(document.RootElement.GetProperty("profiles").EnumerateArray()
                .Select(profile => new ProfileOption(
                    profile.GetProperty("id").GetString() ?? "samsung_tizen_qled",
                    profile.GetProperty("name").GetString() ?? "Perfil compatible",
                    profile.TryGetProperty("brand", out var brand) ? brand.GetString() ?? "Otros" : "Otros"))
                .ToList());
            BrandCombo.ItemsSource = _profiles.Select(profile => profile.Brand).Distinct().OrderBy(brand => brand).ToList();
            var savedProfileId = _preferences.ProfileId;
            var initial = _profiles.FirstOrDefault(profile => profile.Id == savedProfileId) ?? _profiles.FirstOrDefault(profile => profile.Id == "samsung_tizen_qled") ?? _profiles.FirstOrDefault();
            _loadingProfileSelection = true;
            BrandCombo.SelectedItem = initial?.Brand;
            PopulateProfileFamilies(initial?.Id);
            _loadingProfileSelection = false;
        }
        catch
        {
            _profiles.Add(new ProfileOption("samsung_tizen_qled", "Samsung QLED / Neo QLED", "Samsung"));
            BrandCombo.ItemsSource = new[] { "Samsung" };
            _loadingProfileSelection = true;
            BrandCombo.SelectedIndex = 0;
            PopulateProfileFamilies("samsung_tizen_qled");
            _loadingProfileSelection = false;
        }
    }

    private void BrandSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BrandCombo.SelectedItem is not string brand) return;
        PopulateProfileFamilies(_profiles.FirstOrDefault(profile => profile.Brand == brand)?.Id);
    }

    private void ProfileSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingProfileSelection || ProfileCombo.SelectedValue is not string profileId || string.IsNullOrWhiteSpace(profileId)) return;
        try
        {
            SaveUiPreferences(_preferences with { ProfileId = profileId });
        }
        catch { /* Preference persistence should never interrupt media work. */ }
        if (_selectedFolder is not null) Analyze_Click(this, new RoutedEventArgs());
    }

    private void SaveUiPreferences(UiPreferences preferences)
    {
        var path = UiPreferencesPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(preferences));
            File.Move(temporary, path, overwrite: true);
            _preferences = preferences;
        }
        finally { MediaBridge.TryDelete(temporary); }
    }

    private static UiPreferences LoadUiPreferences()
    {
        try { return File.Exists(UiPreferencesPath) ? JsonSerializer.Deserialize<UiPreferences>(File.ReadAllText(UiPreferencesPath)) ?? new UiPreferences(null) : new UiPreferences(null); }
        catch { return new UiPreferences(null); }
    }

    private void PopulateProfileFamilies(string? preferredId)
    {
        if (BrandCombo.SelectedItem is not string brand) return;
        var families = _profiles.Where(profile => profile.Brand == brand).OrderBy(profile => profile.Name).ToList();
        ProfileCombo.ItemsSource = families;
        ProfileCombo.SelectedValue = families.FirstOrDefault(profile => profile.Id == preferredId)?.Id ?? families.FirstOrDefault()?.Id;
    }

    private async void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasInlineTool) return;
        var dialog = new OpenFolderDialog { Title = "Choose your video library" };
        if (dialog.ShowDialog(this) != true) return;
        await OpenFolderAsync(dialog.FolderName);
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = !_busy && !HasInlineTool && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (_busy || HasInlineTool) return;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
        var firstPath = paths[0];
        var folder = Directory.Exists(firstPath) ? firstPath : Path.GetDirectoryName(firstPath);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) { ActivityText.Text = "Drop a folder or a file from an existing folder."; return; }
        await OpenFolderAsync(folder);
    }

    private async Task OpenFolderAsync(string folder)
    {
        _selectedFolder = folder;
        FolderText.Text = folder;
        SearchText.Clear();
        FilterCombo.SelectedIndex = 0;
        await AnalyzeFolderAsync();
    }

    private async void Analyze_Click(object sender, RoutedEventArgs e) => await AnalyzeFolderAsync();

    private async Task AnalyzeFolderAsync()
    {
        if (_busy || HasInlineTool) return;
        if (string.IsNullOrWhiteSpace(_selectedFolder) || !Directory.Exists(_selectedFolder))
        {
            ActivityText.Text = "Choose an existing folder before analysing.";
            return;
        }

        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null)
        {
            ActivityText.Text = "The analysis engine was not found in FixMyVid.Legacy.";
            return;
        }

        try
        {
            SetAnalysisBusy(true);
            ActivityText.Text = "Analyzing files and checking compatibility…";
            _allResults.Clear(); UpdateDashboard(); ApplyFilter();
            OpenOutputFolderButton.Visibility = Visibility.Collapsed;
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var result = await RunLegacyAnalysisAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            _allResults.Clear();
            _allResults.AddRange(result.Items ?? []);
            UpdateDashboard();
            ApplyFilter();
            ActivityText.Text = _allResults.Count == 0 ? "No supported videos found." : $"{_allResults.Count} video(s) analysed · {result.ProfileName ?? profileId}";
        }
        catch (Exception ex)
        {
            ActivityText.Text = $"The folder could not be analysed: {ex.Message}";
        }
        finally
        {
            SetAnalysisBusy(false);
            UpdateEmptyState();
        }
    }

    private Task<AnalysisResponse> RunLegacyAnalysisAsync(string script, string folder, string profileId, bool includeSubfolders)
        => RunBridgeWithTaskProgressAsync<AnalysisResponse>(MediaBridge.CreateRequest(script, "-BridgeAnalyze", folder, profileId, includeSubfolders));

    private void FilterSelectionChanged(object sender, SelectionChangedEventArgs e) => ApplyFilter();

    private void FilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateDetails();
        UpdateConversionAvailability();
    }

    private void FocusSearch_Executed(object sender, System.Windows.Input.ExecutedRoutedEventArgs e)
    {
        if (HasInlineTool || _busy) return;
        if (_workspaceArea is WorkspaceArea.Queue or WorkspaceArea.Logs) NavigateTo(WorkspaceArea.Conversion);
        SearchText.Focus();
    }

    private void OpenMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void IncludeSubfolders_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedFolder is not null) Analyze_Click(this, new RoutedEventArgs());
    }

    private void ActionSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox checkBox && checkBox.DataContext is AnalysisItem item)
            item.SelectedForAction = checkBox.IsChecked == true;
        UpdateConversionAvailability();
    }

    private List<AnalysisItem> GetActionSelection() =>
        ConversionWorkspace.SelectFiles(_allResults, FilesGrid?.SelectedItem as AnalysisItem);

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _allResults) item.SelectedForAction = false;
        FilesGrid.Items.Refresh();
        UpdateConversionAvailability();
    }

    private void AllFilesFilter_Click(object sender, RoutedEventArgs e) => SetFilter("All files");
    private void CompatibleFilter_Click(object sender, RoutedEventArgs e) => SetFilter("Compatible");
    private void AttentionFilter_Click(object sender, RoutedEventArgs e) => SetFilter("Needs attention");

    private void SetFilter(string value)
    {
        foreach (var candidate in FilterCombo.Items.OfType<ComboBoxItem>())
            if (string.Equals(candidate.Content as string, value, StringComparison.Ordinal)) { FilterCombo.SelectedItem = candidate; return; }
    }

    private void ApplyFilter()
    {
        if (FilesGrid is null || FilterCombo is null) return;
        var selected = (FilterCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "All";
        IEnumerable<AnalysisItem> visible = selected switch
        {
            "Needs attention" => _allResults.Where(item => item.Status != "OK"),
            "Compatible" => _allResults.Where(item => item.Status == "OK"),
            "Errors" => _allResults.Where(item => item.Status == "ERROR"),
            "Health issues" => _allResults.Where(item => item.Health is { Severity: > HealthSeverity.OK }),
            "Health warnings" => _allResults.Where(item => item.Health?.Severity == HealthSeverity.Warning),
            "Health errors" => _allResults.Where(item => item.Health?.Severity == HealthSeverity.Error),
            _ => _allResults
        };
        if (SearchText is not null && !string.IsNullOrWhiteSpace(SearchText.Text))
            visible = visible.Where(item => item.RelativePath.Contains(SearchText.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        var focused = FilesGrid.SelectedItem as AnalysisItem;
        var rows = visible.ToList();
        FilesGrid.ItemsSource = rows;
        FilesGrid.SelectedItem = focused is not null && rows.Contains(focused) ? focused : rows.FirstOrDefault();
        UpdateEmptyState();
        UpdateConversionAvailability();
    }

    private void UpdateEmptyState()
    {
        if (EmptyText is null || FilesGrid is null) return;
        EmptyState.Visibility = FilesGrid.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = _selectedFolder is null ? "Open your video folder" : _busy ? "Scanning folder…" : _allResults.Count == 0 ? "No videos found" : "No matching videos";
        EmptyText.Text = _selectedFolder is null ? "Fix My Vid will inspect the videos when you open it." : _allResults.Count > 0 ? "Try a different search or filter." : "";
    }

    private void UpdateDashboard()
    {
        var compatible = _allResults.Count(item => item.Status == "OK");
        TotalText.Text = _allResults.Count.ToString();
        CompatibleText.Text = compatible.ToString();
        AttentionText.Text = (_allResults.Count - compatible).ToString();
    }

    private void UpdateConversionAvailability()
    {
        if (!_workspaceReady) return;
        UpdateQuickActions();
    }

    private void UpdateDetails()
    {
        if (DetailsContent is null || FilesGrid is null) return;
        var item = FilesGrid.SelectedItem as AnalysisItem;
        DetailsTitle.Text = item?.RelativePath ?? "Select a video";
        DetailsContent.Visibility = item is null ? Visibility.Collapsed : Visibility.Visible;
        if (item is null) return;
        var uniqueReasons = (item.Reasons ?? [])
            .Where(reason => !string.IsNullOrWhiteSpace(reason))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        DetailsStatus.Text = item.DisplayStatus;
        HealthDetails.Text = item.Health is { } health ? $"{health.Severity} · {(health.Deep ? "Deep" : "Quick")}\n{health.Summary}" : "Not scanned";
        DetailsTitle.ToolTip = item.FilePath;
        DetailsVideo.Text = item.VideoDimensions;
        var picture = string.Join(" · ", new[] { item.VideoRange, item.FrameRateLabel, item.PixelFormat }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        DetailsPicture.Text = picture.Length == 0 ? "—" : picture;
        DetailsContainer.Text = string.IsNullOrWhiteSpace(item.Container) ? "—" : item.Container.ToUpperInvariant();
        DetailsAudio.Text = string.IsNullOrWhiteSpace(item.AudioCodecs) ? "—" : item.AudioCodecs;
        DetailsSubtitles.Text = string.IsNullOrWhiteSpace(item.SubtitleCodecs) ? "—" : item.SubtitleCodecs;
        DetailsReasons.Text = uniqueReasons.Count == 0 ? "No issues reported" : string.Join("\n", uniqueReasons);
    }

    private void SelectSeason_Click(object sender, RoutedEventArgs e)
    {
        var reference = FilesGrid.SelectedItem as AnalysisItem ?? GetActionSelection().FirstOrDefault();
        if (reference is null) { ActivityText.Text = "Select one episode first, then use Select detected season to select its whole season."; return; }
        var season = DetectSeason(reference.RelativePath);
        if (season is null) { ActivityText.Text = "No season-and-episode pattern was found in the selected filename. Expected S01E02 or 1x02."; return; }
        var visible = FilesGrid.ItemsSource as IEnumerable<AnalysisItem> ?? _allResults;
        var matches = visible.Where(item => string.Equals(DetectSeason(item.RelativePath), season, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var item in matches) item.SelectedForAction = true;
        FilesGrid.Items.Refresh();
        UpdateConversionAvailability();
        ActivityText.Text = $"Added {matches.Count} episode(s) from {season} to the action selection.";
    }

    private static string? DetectSeason(string value)
    {
        var standard = Regex.Match(value, @"\b[Ss](\d{1,2})[ ._-]?[Ee]\d{1,3}\b");
        if (standard.Success) return $"S{int.Parse(standard.Groups[1].Value):00}";
        var alternate = Regex.Match(value, @"\b(\d{1,2})x\d{1,3}\b", RegexOptions.IgnoreCase);
        return alternate.Success ? $"S{int.Parse(alternate.Groups[1].Value):00}" : null;
    }

    private void SearchText_Changed(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void SelectVisible_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasInlineTool) return;
        foreach (var item in FilesGrid.Items.OfType<AnalysisItem>().Where(item => item.Status != "ERROR")) item.SelectedForAction = true;
        FilesGrid.Items.Refresh();
        UpdateConversionAvailability();
    }

    private void ExportReport_Click(object sender, RoutedEventArgs e)
    {
        if (_allResults.Count == 0) { ActivityText.Text = "Analyse a folder before exporting a report."; return; }
        var picker = new SaveFileDialog { Title = "Save compatibility report", Filter = "JSON report (*.json)|*.json", FileName = "fixmyvid-report.json" };
        if (picker.ShowDialog() != true) return;
        try
        {
            var report = new { CreatedAt = DateTimeOffset.Now, Folder = _selectedFolder, Profile = ProfileCombo.SelectedValue as string, Files = _allResults };
            File.WriteAllText(picker.FileName, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            ActivityText.Text = $"Report exported: {picker.FileName}";
        }
        catch (Exception ex) { ActivityText.Text = $"The report could not be exported: {ex.Message}"; }
    }

    private static string? LocateLegacyFile(string fileName)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "FixMyVid.Legacy", fileName);
            if (File.Exists(candidate)) return candidate;
            current = current.Parent;
        }
        return null;
    }

}
