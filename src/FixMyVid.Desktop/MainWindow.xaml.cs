using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace FixMyVid.Next;

public partial class MainWindow : Window
{
    internal LibraryViewModel Library { get; } = new();
    private bool _filtering;
    private readonly List<ProfileOption> _profiles = [];
    private bool _loadingProfileSelection;
    private bool _busy;
    private UiPreferences _preferences = LoadUiPreferences();
    private string? _selectedFolder;
    private string[]? _droppedFiles;
    private ProbeEntry[] _probes = [];
    private static string UiPreferencesPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FixMyVid", "ui-preferences.json");

    public MainWindow()
    {
        InitializeComponent();
        LoadProfiles();
        InitializeWorkspace();
        UpdateQuickActions();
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
            foreach (var image in _realized) CancelStill(image);
            Stills.Clear();
            _automaticScan?.Cancel();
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
        }
        catch
        {
            _profiles.Add(new ProfileOption("samsung_tizen_qled", "Samsung QLED / Neo QLED", "Samsung"));
        }
        _loadingProfileSelection = true;
        ProfileCombo.ItemsSource = _profiles.OrderBy(profile => profile.Brand).ThenBy(profile => profile.Name).ToList();
        ProfileCombo.SelectedValue = _profiles.FirstOrDefault(p => p.Id == _preferences.ProfileId)?.Id
            ?? _profiles.FirstOrDefault(p => p.Id == "samsung_tizen_qled")?.Id ?? _profiles.FirstOrDefault()?.Id;
        _loadingProfileSelection = false;
    }

    private async void ProfileSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingProfileSelection || ProfileCombo.SelectedValue is not string profileId || string.IsNullOrWhiteSpace(profileId)) return;
        try
        {
            SaveUiPreferences(_preferences with { ProfileId = profileId });
        }
        catch { /* Preference persistence should never interrupt media work. */ }
        if (_selectedFolder is not null) await AnalyzeFolderAsync(profileChanged: true);
    }

    private void SaveUiPreferences(UiPreferences preferences)
    {
        WorkflowJson.Write(UiPreferencesPath, preferences);
        _preferences = preferences;
    }

    private static UiPreferences LoadUiPreferences()
    {
        try { return File.Exists(UiPreferencesPath) ? WorkflowJson.Read<UiPreferences>(UiPreferencesPath) : new UiPreferences(null); }
        catch { return new UiPreferences(null); }
    }

    private async void ChooseVideos_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasInlineTool) return;
        var dialog = new OpenFileDialog
        {
            Title = "Choose videos",
            Multiselect = true,
            Filter = "Video files|*.mkv;*.mp4;*.m4v;*.avi;*.mov;*.wmv;*.ts;*.m2ts;*.mpg;*.mpeg;*.webm;*.divx;*.flv|All files|*.*"
        };
        if (dialog.ShowDialog(this) == true) await OpenDropAsync(dialog.FileNames);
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
        _probes = [];
        _selectedFolder = folder;
        _droppedFiles = files;
        FolderText.Text = files is null ? folder : files.Length == 1 ? files[0] : $"{files.Length} selected files · {folder}";
        _filtering = true;
        try { SearchText.Clear(); FilterCombo.SelectedIndex = 0; }
        finally { _filtering = false; }
        if (_workspaceArea is WorkspaceArea.Queue or WorkspaceArea.Logs) NavigateTo(WorkspaceArea.Conversion);
        await AnalyzeFolderAsync();
    }

    private async void Analyze_Click(object sender, RoutedEventArgs e)
    {
        _probes = [];
        await AnalyzeFolderAsync();
    }

    private async Task AnalyzeFolderAsync(bool profileChanged = false)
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
            Stills.Clear();
            SetAnalysisBusy(true);
            ActivityText.Text = "Analyzing files and checking compatibility…";
            var prior = profileChanged ? Library.Items.ToDictionary(x => x.FilePath, StringComparer.OrdinalIgnoreCase) : null;
            var focus = (FilesGrid.SelectedItem as AnalysisItem)?.FilePath;
            if (!profileChanged) { Library.Items.Clear(); UpdateDashboard(); ApplyFilter(); }
            ClearOutput();
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var result = await RunLegacyAnalysisAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            if (prior != null)
            {
                var oldKeys = _probes.Select(p => p.Key).ToHashSet();
                var unchanged = result.Probes.Where(p => oldKeys.Contains(p.Key)).Select(p => p.Key.Split('|'))
                    .Where(parts => parts.Length == 6).Select(parts => parts[3]).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var file in result.Items ?? [])
                {
                    if (!prior.TryGetValue(file.FilePath, out var previous)) continue;
                    file.SelectedForAction = previous.SelectedForAction;
                    if (!unchanged.Contains(file.FilePath)) continue;
                    file.PendingTracks = previous.PendingTracks;
                    file.Extras = previous.Extras;
                    file.Health = previous.Health;
                }
                Library.Items.Clear();
            }
            _probes = result.Probes;
            Library.Items.AddRange(result.Items ?? []);
            UpdateDashboard();
            ApplyFilter();
            if (profileChanged && Library.Visible.FirstOrDefault(x => x.FilePath == focus) is { } restored)
                FilesGrid.SelectedItem = restored;
            ActivityText.Text = Library.Items.Count == 0 ? "No supported videos found." : "Analysis complete  ·  Originals unchanged";
        }
        catch (Exception ex)
        {
            if (profileChanged) { Library.Items.Clear(); UpdateDashboard(); ApplyFilter(); }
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
        return RunBridgeWithTaskProgressAsync<AnalysisResponse>(request, _probes);
    }

    private void FilterSelectionChanged(object sender, SelectionChangedEventArgs e) => ApplyFilter();

    private void FilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filtering) return;
        ClearOutput();
        PlanScroll.ScrollToHome();
        UpdateDetails();
        ScheduleQuickScan();
        UpdateQuickActions();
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

    private async void IncludeSubfolders_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedFolder is not null) await AnalyzeFolderAsync();
    }

    private void ActionSelectionChanged(object sender, RoutedEventArgs e)
    {
        ClearOutput();
        if (sender is CheckBox checkBox && checkBox.DataContext is AnalysisItem item)
            item.SelectedForAction = checkBox.IsChecked == true;
        UpdateQuickActions();
    }

    private LibrarySelection CurrentSelection => Library.Selection(FilesGrid.SelectedItem as AnalysisItem);
    private List<AnalysisItem> GetActionSelection() => CurrentSelection.Targets;

    private void UpdateBatchNotice(LibrarySelection selection)
    {
        var marked = selection.Marked;
        var hidden = selection.Hidden;
        BatchNotice.Visibility = marked.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        BatchNotice.IsEnabled = !_busy && !HasInlineTool;
        ShowBatch.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
        UseVisible.Visibility = hidden > 0 && hidden < marked.Count ? Visibility.Visible : Visibility.Collapsed;
        BatchStatus.Text = hidden > 0 ? $"Batch paused · {hidden} of {marked.Count} hidden" :
            marked.Count == 1 ? $"Batch · {Path.GetFileName(marked[0].RelativePath)}" : $"Batch · {marked.Count} marked";
        if (selection.HasErrors)
            BatchStatus.Text = "Batch paused · uncheck unreadable files";
        BatchStatus.ToolTip = string.Join(Environment.NewLine, marked.Take(20).Select(item => item.RelativePath));
    }

    private void ShowBatch_Click(object sender, RoutedEventArgs e)
    {
        SearchText.Clear();
        FilterCombo.SelectedIndex = 0;
        FilesGrid.SelectedItem = Library.Items.FirstOrDefault(item => item.SelectedForAction);
    }

    private void UseVisible_Click(object sender, RoutedEventArgs e)
    {
        ClearOutput();
        Library.ClearMarks(hiddenOnly: true);
        UpdateQuickActions();
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        ClearOutput();
        Library.ClearMarks();
        UpdateQuickActions();
    }

    private void SetFilter(LibraryFilter filter) => FilterCombo.SelectedValue = filter.ToString();

    private void ApplyFilter()
    {
        if (_filtering || FilesGrid is null || FilterCombo is null) return;
        Enum.TryParse<LibraryFilter>(FilterCombo.SelectedValue as string, out var filter);
        var previous = FilesGrid.SelectedItem as AnalysisItem;
        var focus = Library.Filter(filter, SearchText?.Text, previous);
        _filtering = true;
        try
        {
            if (!ReferenceEquals(FilesGrid.ItemsSource, Library.Visible)) FilesGrid.ItemsSource = Library.Visible;
            FilesGrid.SelectedItem = focus;
        }
        finally { _filtering = false; }
        if (previous != focus) ClearOutput();
        UpdateDetails();
        ScheduleQuickScan();
        UpdateEmptyState();
        UpdateQuickActions();
    }

    private void UpdateEmptyState()
    {
        if (EmptyText is null || FilesGrid is null) return;
        var empty = FilesGrid.Items.Count == 0;
        var start = Library.Items.Count == 0 && !_busy;
        EmptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        StartActions.Visibility = start ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = _busy ? "Scanning folder…" : _selectedFolder is null ? "Choose videos to work on" :
            start ? "No videos to show" : "No matching videos";
        EmptyText.Text = _busy ? "Reading video and audio tracks." : start ?
            "Drop videos here or open a folder to check playback compatibility." : "Try a different search or filter.";
        LibraryCount.Text = Library.Visible.Count == Library.Items.Count
            ? $"{Library.Items.Count} video{(Library.Items.Count == 1 ? "" : "s")}"
            : $"{Library.Visible.Count} of {Library.Items.Count} videos";
        ApplyWorkspaceLayout();
    }

    private void UpdateDashboard()
    {
        WorkspaceTitle.Text = _selectedFolder is null ? "Library" : new DirectoryInfo(_selectedFolder).Name;
        WorkspaceTitle.ToolTip = FolderText.Text;
        var compatible = Library.Items.Count(item => item.Status == "OK");
        foreach (ComboBoxItem item in FilterCombo.Items)
            item.Content = item.Tag switch
            {
                "All" => $"All files  ·  {Library.Items.Count}",
                "Attention" => $"Review  ·  {Library.Items.Count - compatible}",
                "Compatible" => $"Compatible  ·  {compatible}",
                _ => item.Content
            };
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
        var season = LibraryViewModel.DetectSeason(reference.RelativePath);
        if (season is null || reference.Status == "ERROR")
        {
            ActivityText.Text = "Choose a readable episode with a series name or folder and S01E02 or 1x02.";
            return;
        }
        ClearOutput();
        var added = Library.MarkVisible(item => LibraryViewModel.DetectSeason(item.RelativePath) == season);
        UpdateQuickActions();
        ActivityText.Text = $"Added {added} episode(s) from {season.Value.Title} · S{season.Value.Number:00}.";
    }

    private void SearchText_Changed(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void SelectVisible_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasInlineTool) return;
        ClearOutput();
        Library.MarkVisible();
        UpdateQuickActions();
    }

    private void ExportReport_Click(object sender, RoutedEventArgs e)
    {
        if (Library.Items.Count == 0) { ActivityText.Text = "Analyse a folder before exporting a report."; return; }
        var picker = new SaveFileDialog { Title = "Save compatibility report", Filter = "JSON report (*.json)|*.json", FileName = "fixmyvid-report.json" };
        if (picker.ShowDialog() != true) return;
        try
        {
            var report = new { CreatedAt = DateTimeOffset.Now, Folder = _selectedFolder, Profile = ProfileCombo.SelectedValue as string, Files = Library.Items };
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
