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
    private HashSet<AnalysisItem> _visibleRows = [];
    private readonly List<ProfileOption> _profiles = [];
    private bool _loadingProfileSelection;
    private bool _busy;
    private UiPreferences _preferences = LoadUiPreferences();
    private string? _selectedFolder;
    private string[]? _droppedFiles;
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
        await OpenDropAsync(paths);
    }

    internal async Task OpenDropAsync(string[] paths)
    {
        if (_busy || HasInlineTool || paths.Length == 0) return;
        if (paths.Length == 1 && Directory.Exists(paths[0]))
        {
            await OpenFolderAsync(paths[0]);
            return;
        }
        if (!paths.All(File.Exists))
        {
            ActivityText.Text = "Drop one folder or a selection of existing video files.";
            return;
        }
        var files = paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var root = new FileInfo(files[0]).Directory;
        foreach (var file in files)
        {
            while (root is not null && !file.StartsWith(root.FullName.TrimEnd('\\') + "\\",
                StringComparison.OrdinalIgnoreCase)) root = root.Parent;
            if (root is null)
            {
                ActivityText.Text = "Drop files from one drive or network share at a time.";
                return;
            }
        }
        await OpenLibraryAsync(root!.FullName, files);
    }

    private Task OpenFolderAsync(string folder) => OpenLibraryAsync(folder, null);

    private async Task OpenLibraryAsync(string folder, string[]? files)
    {
        _selectedFolder = folder;
        _droppedFiles = files;
        FolderText.Text = files is null ? folder : files.Length == 1 ? files[0] : $"{files.Length} dropped files · {folder}";
        _allResults.Clear();
        ClearOutput();
        SearchText.Clear();
        FilterCombo.SelectedIndex = 0;
        UpdateDashboard();
        ApplyFilter();
        if (_workspaceArea is WorkspaceArea.Queue or WorkspaceArea.Logs) NavigateTo(WorkspaceArea.Conversion);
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
            ClearOutput();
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
            ActivityText.Text = ex.Message.Contains("cancelled by user", StringComparison.OrdinalIgnoreCase)
                ? "Analysis cancelled." : $"Analysis failed: {ex.Message}";
        }
        finally
        {
            SetAnalysisBusy(false);
            UpdateEmptyState();
        }
    }

    private Task<AnalysisResponse> RunLegacyAnalysisAsync(string script, string folder, string profileId, bool includeSubfolders)
    {
        var request = MediaBridge.CreateRequest(script, "-BridgeAnalyze", folder, profileId, includeSubfolders);
        if (_droppedFiles is { Length: > 0 } files)
        {
            request.ArgumentList.Add("-BridgeFilePath");
            foreach (var file in files) request.ArgumentList.Add(file);
        }
        return RunBridgeWithTaskProgressAsync<AnalysisResponse>(request);
    }

    private void FilterSelectionChanged(object sender, SelectionChangedEventArgs e) => ApplyFilter();

    private void FilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ClearOutput();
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
        ClearOutput();
        if (sender is CheckBox checkBox && checkBox.DataContext is AnalysisItem item)
            item.SelectedForAction = checkBox.IsChecked == true;
        UpdateConversionAvailability();
    }

    private List<AnalysisItem> GetActionSelection()
    {
        if (_allResults.Any(item => item.SelectedForAction && (item.Status == "ERROR" || !_visibleRows.Contains(item)))) return [];
        return ConversionWorkspace.SelectFiles(_allResults, FilesGrid.SelectedItem as AnalysisItem);
    }

    private bool HasHiddenMarks => _allResults.Any(item => item.SelectedForAction && !_visibleRows.Contains(item));

    private void UpdateBatchNotice()
    {
        var marked = _allResults.Where(item => item.SelectedForAction).ToList();
        var hidden = marked.Count(item => !_visibleRows.Contains(item));
        BatchNotice.Visibility = marked.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        BatchNotice.IsEnabled = !_busy && !HasInlineTool;
        ShowBatch.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
        UseVisible.Visibility = hidden > 0 && hidden < marked.Count ? Visibility.Visible : Visibility.Collapsed;
        BatchStatus.Text = hidden > 0 ? $"Batch paused · {hidden} of {marked.Count} hidden" :
            marked.Count == 1 ? $"Batch · {Path.GetFileName(marked[0].RelativePath)}" : $"Batch · {marked.Count} marked";
        if (marked.Any(item => item.Status == "ERROR"))
            BatchStatus.Text = "Batch paused · uncheck unreadable files";
        BatchStatus.ToolTip = string.Join(Environment.NewLine, marked.Take(20).Select(item => item.RelativePath));
    }

    private void ShowBatch_Click(object sender, RoutedEventArgs e)
    {
        SearchText.Clear();
        FilterCombo.SelectedIndex = 0;
        FilesGrid.SelectedItem = _allResults.FirstOrDefault(item => item.SelectedForAction);
    }

    private void UseVisible_Click(object sender, RoutedEventArgs e)
    {
        ClearOutput();
        foreach (var item in _allResults.Where(item => !_visibleRows.Contains(item))) item.SelectedForAction = false;
        UpdateConversionAvailability();
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        ClearOutput();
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
        _visibleRows = rows.ToHashSet();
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
        if (season is null || reference.Status == "ERROR")
        {
            ActivityText.Text = "Choose a readable episode with a series name or folder and S01E02 or 1x02.";
            return;
        }
        var matches = _visibleRows.Where(item => item.Status != "ERROR" && DetectSeason(item.RelativePath) == season).ToList();
        var added = matches.Count(item => !item.SelectedForAction);
        ClearOutput();
        foreach (var item in matches) item.SelectedForAction = true;
        FilesGrid.Items.Refresh();
        UpdateConversionAvailability();
        ActivityText.Text = $"Added {added} episode(s) from {season.Value.Title} · S{season.Value.Number:00}.";
    }

    internal static (string Directory, string Title, int Number)? DetectSeason(string value)
    {
        var name = Path.GetFileNameWithoutExtension(value);
        var match = Regex.Match(name, @"(?<![\p{L}\d])(?:s(?<season>[0-9]{1,2})[ ._-]?e|(?<season>[0-9]{1,2})x)[0-9]{1,3}(?!\d)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        var folder = Path.GetDirectoryName(value) ?? "";
        var title = Regex.Replace(name[..match.Index], @"[ ._-]+", " ").Trim();
        if (title.Length == 0)
        {
            title = Path.GetFileName(folder);
            if (Regex.IsMatch(title, @"^(?:season|temporada|s)[ ._-]*\d+$", RegexOptions.IgnoreCase))
                title = Path.GetFileName(Path.GetDirectoryName(folder)) ?? "";
            if (title.Length == 0) return null;
        }
        return (folder.ToUpperInvariant(), title.ToUpperInvariant(), int.Parse(match.Groups["season"].Value));
    }

    private void SearchText_Changed(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void SelectVisible_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasInlineTool) return;
        ClearOutput();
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
