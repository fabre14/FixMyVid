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
    private string? _selectedFolder;
    private string? _conversionCancelSignalPath;
    private string? _conversionProgressPath;
    private DateTimeOffset _conversionStartedAt;
    private readonly DispatcherTimer _conversionProgressTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private static string UiPreferencesPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FixMyVid", "ui-preferences.json");

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = $"v{AppInfo.Version}";
        _conversionProgressTimer.Tick += ConversionProgressTimer_Tick;
        LoadProfiles();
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
            var savedProfileId = LoadUiPreferences().ProfileId;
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
            Directory.CreateDirectory(Path.GetDirectoryName(UiPreferencesPath)!);
            File.WriteAllText(UiPreferencesPath, JsonSerializer.Serialize(new UiPreferences(profileId)));
        }
        catch { /* Preference persistence should never interrupt media work. */ }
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

    private void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose your video library" };
        if (dialog.ShowDialog() != true) return;
        _selectedFolder = dialog.FolderName;
        FolderText.Text = _selectedFolder;
        ActivityText.Text = "Folder selected. Analysing it locally…";
        Analyze_Click(this, new RoutedEventArgs());
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
        var firstPath = paths[0];
        var folder = Directory.Exists(firstPath) ? firstPath : Path.GetDirectoryName(firstPath);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) { ActivityText.Text = "Drop a folder or a file from an existing folder."; return; }
        _selectedFolder = folder;
        FolderText.Text = folder;
        ActivityText.Text = paths.Length > 1 ? $"{paths.Length} items dropped. Analysing their containing folder locally…" : "Folder selected by drag and drop. Analysing it locally…";
        Analyze_Click(this, new RoutedEventArgs());
    }

    private async void Analyze_Click(object sender, RoutedEventArgs e)
    {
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
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var result = await RunLegacyAnalysisAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            _allResults.Clear();
            _allResults.AddRange(result.Items ?? []);
            UpdateDashboard();
            ApplyFilter();
            ActivityText.Text = $"Analysis completed with profile {result.ProfileName ?? profileId}.";
        }
        catch (Exception ex)
        {
            ActivityText.Text = $"The folder could not be analysed: {ex.Message}";
        }
        finally
        {
            SetAnalysisBusy(false);
        }
    }

    private static async Task<AnalysisResponse> RunLegacyAnalysisAsync(string script, string folder, string profileId, bool includeSubfolders)
    {
        var startInfo = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(script);
        startInfo.ArgumentList.Add("-BridgeAnalyze");
        startInfo.ArgumentList.Add("-Carpeta");
        startInfo.ArgumentList.Add(folder);
        startInfo.ArgumentList.Add("-TVProfileId");
        startInfo.ArgumentList.Add(profileId);
        if (!includeSubfolders) startInfo.ArgumentList.Add("-NoSubfolders");
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The local analysis process could not be started.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await outputTask;
        var errors = await errorTask;
        if (string.IsNullOrWhiteSpace(output)) throw new InvalidOperationException(string.IsNullOrWhiteSpace(errors) ? "The local analysis process returned no results." : errors.Trim());
        var result = JsonSerializer.Deserialize<AnalysisResponse>(output, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidOperationException("The local analysis response was invalid.");
        if (!string.IsNullOrWhiteSpace(result.Error)) throw new InvalidOperationException(result.Error);
        return result;
    }

    private void FilterSelectionChanged(object sender, SelectionChangedEventArgs e) => ApplyFilter();

    private void FilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateDetails();
    }

    private void FilesGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindVisualParent<CheckBox>(source) is not null) return;
        if (FilesGrid.SelectedItem is not AnalysisItem item) return;
        item.SelectedForAction = !item.SelectedForAction;
        FilesGrid.Items.Refresh();
        UpdateConversionAvailability();
    }

    private static T? FindVisualParent<T>(DependencyObject source) where T : DependencyObject
    {
        for (DependencyObject? current = source; current is not null; current = System.Windows.Media.VisualTreeHelper.GetParent(current))
            if (current is T match) return match;
        return null;
    }

    private void ActionSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox checkBox && checkBox.DataContext is AnalysisItem item)
            item.SelectedForAction = checkBox.IsChecked == true;
        UpdateConversionAvailability();
    }

    private List<AnalysisItem> GetActionSelection(bool includeErrors = false) => _allResults
        .Where(item => item.SelectedForAction && (includeErrors || item.Status != "ERROR"))
        .ToList();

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
            _ => _allResults
        };
        FilesGrid.ItemsSource = visible.ToList();
        UpdateConversionAvailability();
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
        if (FilesGrid is null || ConvertButton is null || AnalyzeButton is null) return;
        var selected = GetActionSelection();
        var count = selected.Count(item => item.HasSafeAutomaticConversion);
        ConvertButton.IsEnabled = count > 0 && AnalyzeButton.IsEnabled;
        ConvertButton.Content = count switch
        {
            0 => "Fix compatibility",
            1 => "Fix 1 file",
            _ => $"Fix {count} files"
        };
        if (SelectedCountText is not null)
            SelectedCountText.Text = selected.Count switch
            {
                0 => "Tick one or more files",
                1 => "1 file selected",
                _ => $"{selected.Count} files selected"
            };
    }

    private void UpdateDetails()
    {
        if (DetailsText is null || FilesGrid is null) return;
        var focused = FilesGrid.SelectedItem as AnalysisItem;
        if (focused is null)
        {
            DetailsText.Text = "Click a file to inspect its tracks, detected issues and recommended action.";
            return;
        }
        var item = focused;
        var uniqueReasons = item.Reasons
            .Where(reason => !string.IsNullOrWhiteSpace(reason))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var issues = uniqueReasons.Count == 0 ? "No issues detected." : string.Join(" · ", uniqueReasons);
        var conversion = item.HasSafeAutomaticConversion ? item.Action : "No safe automatic conversion is available for this file.";
        DetailsText.Text = $"File\n{item.RelativePath}\n\nVideo\n{item.VideoSummary} · {item.Container}\n\nAudio\n{item.AudioCodecs}\n\nSubtitles\n{item.SubtitleCodecs}\n\nStatus\n{item.DisplayStatus}\n\nReview notes\n{issues}\n\nRecommended action\n{conversion}";
    }

    private async void Convert_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetActionSelection().Where(item => item.HasSafeAutomaticConversion).ToList();
        if (selected.Count > 0) await ConvertSelectedAsync(selected, null);
    }

    private async Task ConvertSelectedAsync(List<AnalysisItem> selected, string? manualConversionType)
    {
        var actionDescription = string.IsNullOrWhiteSpace(manualConversionType) ? "the recommended actions" : "the chosen manual action";
        var confirmation = MessageBox.Show($"{actionDescription} will be applied to {selected.Count} file(s), creating _fixed outputs beside the originals. Originals will not be changed. Continue?", "Confirm conversion", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes) return;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true);
            ActivityText.Text = $"Converting {selected.Count} file(s) safely…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            _conversionCancelSignalPath = Path.Combine(Path.GetTempPath(), $"FixMyVid_cancel_{Guid.NewGuid():N}.signal");
            _conversionProgressPath = Path.Combine(Path.GetTempPath(), $"FixMyVid_progress_{Guid.NewGuid():N}.json");
            _conversionStartedAt = DateTimeOffset.Now;
            CancelConversionButton.Visibility = Visibility.Visible;
            CancelConversionButton.IsEnabled = true;
            AnalysisProgress.IsIndeterminate = false; AnalysisProgress.Value = 0; _conversionProgressTimer.Start();
            var result = await RunLegacyConversionAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true, selected.Select(item => item.FilePath), manualConversionType, _conversionCancelSignalPath, _conversionProgressPath);
            if (!string.IsNullOrWhiteSpace(result.Error)) throw new InvalidOperationException(result.Error);
            ActivityText.Text = $"Conversion completed: {result.Converted} _fixed file(s) created. Originals are unchanged.";
            OpenOutputFolderButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ActivityText.Text = ex.Message.Contains("cancelled by user", StringComparison.OrdinalIgnoreCase)
                ? "Conversion cancelled. Completed _fixed files were kept and the active partial output was removed."
                : $"Conversion could not be completed: {ex.Message}";
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(_conversionCancelSignalPath) && File.Exists(_conversionCancelSignalPath)) File.Delete(_conversionCancelSignalPath);
            _conversionProgressTimer.Stop(); if (!string.IsNullOrWhiteSpace(_conversionProgressPath) && File.Exists(_conversionProgressPath)) File.Delete(_conversionProgressPath); _conversionProgressPath = null; AnalysisProgress.IsIndeterminate = true;
            _conversionCancelSignalPath = null;
            CancelConversionButton.Visibility = Visibility.Collapsed;
            SetAnalysisBusy(false);
            UpdateConversionAvailability();
        }
    }

    private async void Tracks_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetActionSelection();
        if (selected.Count == 0)
        {
            ActivityText.Text = "Select one or more analyzed files to edit their media tracks.";
            return;
        }
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true);
            ActivityText.Text = "Reading media tracks from the reference file…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var inspect = await RunTrackInspectionAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true, selected[0].FilePath);
            if (!string.IsNullOrWhiteSpace(inspect.Error)) throw new InvalidOperationException(inspect.Error);
            var tracks = inspect.Items ?? [];
            var dialog = new TracksWindow(tracks.Where(track => track.Type == "video").Select(track => new TrackOption(track.Position, track.Label)), tracks.Where(track => track.Type == "audio").Select(track => new TrackOption(track.Position, track.Label)), tracks.Where(track => track.Type == "subtitle").Select(track => new TrackOption(track.Position, track.Label))) { Owner = this };
            SetAnalysisBusy(false);
            if (dialog.ShowDialog() != true || dialog.Selection is null) return;
            var confirmation = MessageBox.Show($"{selected.Count} _fixed file(s) will be created with the chosen tracks. Originals are never changed. Continue?", "Confirm track selection", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes) return;
            SetAnalysisBusy(true);
            ActivityText.Text = $"Applying the chosen tracks to {selected.Count} file(s)…";
            var result = await RunTrackApplyAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true, selected.Select(item => item.FilePath), dialog.Selection);
            if (!string.IsNullOrWhiteSpace(result.Error)) throw new InvalidOperationException(result.Error);
            ActivityText.Text = $"Acción por lote completada: {result.Converted} archivo(s) _fixed creados.";
        }
        catch (Exception ex)
        {
            ActivityText.Text = $"The chosen tracks could not be applied: {ex.Message}";
        }
        finally
        {
            SetAnalysisBusy(false);
            UpdateConversionAvailability();
        }
    }

    private async void BatchProfile_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetActionSelection();
        if (selected.Count == 0) { ActivityText.Text = "Select one or more analyzed files before applying a batch media profile."; return; }
        var dialog = new BatchProfileWindow { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Selection is null) return;
        var languages = new List<string>(); if (dialog.Selection.Spanish) languages.Add("spa"); if (dialog.Selection.English) languages.Add("eng");
        var subtitleLanguages = new List<string>(); if (dialog.Selection.SubtitleSpanish) subtitleLanguages.Add("spa"); if (dialog.Selection.SubtitleEnglish) subtitleLanguages.Add("eng");
        var subtitleSummary = dialog.Selection.RemoveSubtitles ? "remove all subtitles" : dialog.Selection.KeepAllSubtitles ? "keep all subtitles" : $"keep only selected subtitle languages{(dialog.Selection.OtherSubtitles ? " plus other languages" : "")}";
        var summary = $"The profile will inspect each file independently, keep {(dialog.Selection.BestAudio ? "the best" : "all")} matching audio track(s), {subtitleSummary}{(dialog.Selection.ConvertAudio ? ", and convert retained audio to AC3 640k 5.1" : "")}. Originals remain unchanged.";
        if (MessageBox.Show(summary + "\n\nContinue?", "Confirm batch media profile", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = $"Applying language-aware profile to {selected.Count} file(s)…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var startInfo = NewBridgeStartInfo(script, "-BridgeApplyLanguageProfile", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            if (languages.Count > 0) { startInfo.ArgumentList.Add("-BridgeAudioLanguage"); foreach (var language in languages) startInfo.ArgumentList.Add(language); }
            if (dialog.Selection.OtherAudio) startInfo.ArgumentList.Add("-BridgeKeepOtherAudio");
            if (dialog.Selection.BestAudio) startInfo.ArgumentList.Add("-BridgeKeepBestAudio");
            if (dialog.Selection.RemoveSubtitles) startInfo.ArgumentList.Add("-BridgeRemoveAllSubtitles");
            if (dialog.Selection.KeepAllSubtitles) startInfo.ArgumentList.Add("-BridgeKeepAllSubtitles");
            if (subtitleLanguages.Count > 0) { startInfo.ArgumentList.Add("-BridgeProfileSubtitleLanguage"); foreach (var language in subtitleLanguages) startInfo.ArgumentList.Add(language); }
            if (dialog.Selection.OtherSubtitles) startInfo.ArgumentList.Add("-BridgeKeepOtherSubtitles");
            if (dialog.Selection.ConvertAudio) startInfo.ArgumentList.Add("-BridgeConvertAudio");
            startInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) startInfo.ArgumentList.Add(filePath);
            var result = await RunBridgeWithTaskProgressAsync<ConversionResponse>(startInfo);
            if (!string.IsNullOrWhiteSpace(result.Error)) throw new InvalidOperationException(result.Error);
            ActivityText.Text = $"Batch audio profile completed: {result.Converted} _fixed file(s) created.";
            OpenOutputFolderButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex) { ActivityText.Text = $"Batch media profile could not be completed: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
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

    private async void Subtitles_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetActionSelection();
        if (selected.Count == 0) { ActivityText.Text = "Select one or more analyzed videos to use subtitle tools."; return; }
        var actionDialog = new SubtitlesWindow { Owner = this };
        if (actionDialog.ShowDialog() != true || actionDialog.Action is null) return;
        switch (actionDialog.Action)
        {
            case SubtitleAction.EmbedSingle: await EmbedSingleSrtAsync(selected); break;
            case SubtitleAction.EmbedBatch: await EmbedBatchSrtsAsync(selected); break;
            case SubtitleAction.Extract: await ExtractSubtitlesAsync(selected); break;
            case SubtitleAction.SearchOpenSubtitles: await SearchOpenSubtitlesAsync(selected, actionDialog.SearchLanguage); break;
        }
    }

    private async Task SearchOpenSubtitlesAsync(List<AnalysisItem> selected, string language)
    {
        if (selected.Count != 1)
        {
            const string message = "OpenSubtitles searches one video at a time. Select exactly one file, then try again.";
            ActivityText.Text = message;
            MessageBox.Show(message, "OpenSubtitles", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Searching OpenSubtitles for SRT files…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var searchInfo = NewBridgeStartInfo(script, "-BridgeSearchOpenSubtitles", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            searchInfo.ArgumentList.Add("-BridgeSearchLanguage"); searchInfo.ArgumentList.Add(language);
            searchInfo.ArgumentList.Add("-BridgeFilePath"); searchInfo.ArgumentList.Add(selected[0].FilePath);
            var search = await RunBridgeAsync<OpenSubtitlesSearchResponse>(searchInfo);
            if (!string.IsNullOrWhiteSpace(search.Error)) throw new InvalidOperationException(search.Error);
            var results = search.Results ?? [];
            if (results.Count == 0) { ActivityText.Text = "OpenSubtitles returned no SRT results for this language."; return; }
            var dialog = new OpenSubtitlesResultsWindow(results) { Owner = this };
            SetAnalysisBusy(false);
            if (dialog.ShowDialog() != true || dialog.SelectedResult is null) return;
            var result = dialog.SelectedResult;
            var confirmation = MessageBox.Show("The SRT will be saved beside the video. You can keep it as an external file or embed it in a new _fixed video afterwards. Continue?", "Confirm download", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirmation != MessageBoxResult.Yes) return;
            SetAnalysisBusy(true); ActivityText.Text = "Downloading selected SRT…";
            var downloadInfo = NewBridgeStartInfo(script, "-BridgeDownloadOpenSubtitle", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            downloadInfo.ArgumentList.Add("-BridgeSearchLanguage"); downloadInfo.ArgumentList.Add(language);
            downloadInfo.ArgumentList.Add("-BridgeSubtitleFileId"); downloadInfo.ArgumentList.Add(result.FileId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (result.Forced) downloadInfo.ArgumentList.Add("-BridgeSubtitleForced"); if (result.HearingImpaired) downloadInfo.ArgumentList.Add("-BridgeSubtitleHearingImpaired");
            downloadInfo.ArgumentList.Add("-BridgeFilePath"); downloadInfo.ArgumentList.Add(selected[0].FilePath);
            var download = await RunBridgeAsync<OpenSubtitlesDownloadResponse>(downloadInfo);
            if (!string.IsNullOrWhiteSpace(download.Error)) throw new InvalidOperationException(download.Error);
            SetAnalysisBusy(false);
            var embed = MessageBox.Show($"SRT saved to:\n{download.OutputPath}\n\nAlso embed it in a new _fixed video?", "Download complete", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (embed != MessageBoxResult.Yes) { ActivityText.Text = "SRT saved beside the video. The original video was not changed."; return; }
            var replace = MessageBox.Show("Remove all existing subtitle tracks before embedding this SRT? Select No to keep them.", "Embed downloaded SRT", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (replace == MessageBoxResult.Cancel) return;
            SetAnalysisBusy(true); ActivityText.Text = "Embedding downloaded SRT…";
            var embedInfo = NewBridgeStartInfo(script, "-BridgeEmbedSrt", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            embedInfo.ArgumentList.Add("-BridgeSrtPath"); embedInfo.ArgumentList.Add(download.OutputPath);
            embedInfo.ArgumentList.Add("-BridgeSubtitleLanguage"); embedInfo.ArgumentList.Add(language == "es" ? "spa" : language);
            if (replace == MessageBoxResult.Yes) embedInfo.ArgumentList.Add("-BridgeReplaceAllSubtitles");
            embedInfo.ArgumentList.Add("-BridgeFilePath"); embedInfo.ArgumentList.Add(selected[0].FilePath);
            var embedded = await RunBridgeAsync<SubtitleResponse>(embedInfo);
            if (!string.IsNullOrWhiteSpace(embedded.Error)) throw new InvalidOperationException(embedded.Error);
            ActivityText.Text = "SRT downloaded and embedded in a new _fixed file. The original remains unchanged.";
        }
        catch (Exception ex)
        {
            var message = $"OpenSubtitles search could not be completed: {ex.Message}";
            ActivityText.Text = message;
            MessageBox.Show(message + "\n\nAdd a personal OpenSubtitles API key in Settings before searching.", "OpenSubtitles", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private async Task EmbedSingleSrtAsync(List<AnalysisItem> selected)
    {
        if (selected.Count != 1) { ActivityText.Text = "Embed SRT to single file requires exactly one selected video."; return; }
        var picker = new OpenFileDialog { Title = "Choose an SRT file", Filter = "SRT subtitles (*.srt)|*.srt" };
        if (picker.ShowDialog() != true) return;
        var replace = MessageBox.Show("Remove all existing subtitle tracks before embedding this SRT? Select No to keep them.", "Embed SRT", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (replace == MessageBoxResult.Cancel) return;
        var confirmation = MessageBox.Show("The SRT will be embedded as Spanish and a new _fixed video will be created. Continue?", "Confirm SRT embedding", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes) return;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Embedding SRT…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var startInfo = NewBridgeStartInfo(script, "-BridgeEmbedSrt", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            startInfo.ArgumentList.Add("-BridgeSrtPath"); startInfo.ArgumentList.Add(picker.FileName);
            startInfo.ArgumentList.Add("-BridgeSubtitleLanguage"); startInfo.ArgumentList.Add("spa");
            if (replace == MessageBoxResult.Yes) startInfo.ArgumentList.Add("-BridgeReplaceAllSubtitles");
            startInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) startInfo.ArgumentList.Add(filePath);
            var result = await RunBridgeAsync<SubtitleResponse>(startInfo);
            if (!string.IsNullOrWhiteSpace(result.Error)) throw new InvalidOperationException(result.Error);
            ActivityText.Text = $"SRT embedded in {result.Completed} video. The original remains unchanged.";
        }
        catch (Exception ex) { ActivityText.Text = $"SRT could not be embedded: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private async Task EmbedBatchSrtsAsync(List<AnalysisItem> selected)
    {
        var folderPicker = new OpenFolderDialog { Title = "Choose the folder containing this season's SRT files" };
        if (folderPicker.ShowDialog() != true) return;
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Matching SRT files by name and episode…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var previewInfo = NewBridgeStartInfo(script, "-BridgeMatchSrtBatch", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            previewInfo.ArgumentList.Add("-BridgeSrtFolder"); previewInfo.ArgumentList.Add(folderPicker.FolderName);
            previewInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) previewInfo.ArgumentList.Add(filePath);
            var preview = await RunBridgeAsync<BatchMatchResponse>(previewInfo);
            if (!string.IsNullOrWhiteSpace(preview.Error)) throw new InvalidOperationException(preview.Error);
            var matches = preview.Matches ?? [];
            var matched = matches.Where(match => !string.IsNullOrWhiteSpace(match.SrtPath)).ToList();
            var previewLines = matches.Take(12).Select(match => $"{match.RelativePath}: {match.Status}");
            var suffix = matches.Count > 12 ? $"\n… and {matches.Count - 12} more." : "";
            SetAnalysisBusy(false);
            var confirmation = MessageBox.Show($"Safe matches: {matched.Count} of {selected.Count}.\n\n{string.Join("\n", previewLines)}{suffix}\n\nOnly safe matches will be processed. Embed these SRT files?", "Batch embedding preview", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirmation != MessageBoxResult.Yes) { ActivityText.Text = "Batch embedding cancelled. No files were changed."; return; }
            if (matched.Count == 0) { ActivityText.Text = "There are no safe SRT matches to embed."; return; }
            var replace = MessageBox.Show("Remove all existing subtitle tracks before embedding each SRT? Select No to keep them.", "Embed batch SRT files", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (replace == MessageBoxResult.Cancel) return;
            SetAnalysisBusy(true); ActivityText.Text = $"Embedding SRT files in {matched.Count} video(s)…";
            var applyInfo = NewBridgeStartInfo(script, "-BridgeEmbedSrtBatch", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            applyInfo.ArgumentList.Add("-BridgeSrtFolder"); applyInfo.ArgumentList.Add(folderPicker.FolderName);
            applyInfo.ArgumentList.Add("-BridgeSubtitleLanguage"); applyInfo.ArgumentList.Add("spa");
            if (replace == MessageBoxResult.Yes) applyInfo.ArgumentList.Add("-BridgeReplaceAllSubtitles");
            applyInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) applyInfo.ArgumentList.Add(filePath);
            var result = await RunBridgeAsync<BatchSubtitleResponse>(applyInfo);
            if (!string.IsNullOrWhiteSpace(result.Error)) throw new InvalidOperationException(result.Error);
            ActivityText.Text = $"SRT files embedded in {result.Completed} video(s); {result.Skipped} were skipped because no safe match was found.";
        }
        catch (Exception ex) { ActivityText.Text = $"Batch SRT embedding could not be completed: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private async Task ExtractSubtitlesAsync(List<AnalysisItem> selected)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Reading subtitle tracks from the reference file…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var inspect = await RunTrackInspectionAsync(script, _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true, selected[0].FilePath);
            if (!string.IsNullOrWhiteSpace(inspect.Error)) throw new InvalidOperationException(inspect.Error);
            var tracks = (inspect.Items ?? []).Where(track => track.Type == "subtitle").Select(track => new TrackOption(track.Position, track.Label)).ToList();
            if (tracks.Count == 0) { ActivityText.Text = "The reference file has no subtitle tracks."; return; }
            var dialog = new SubtitleExtractWindow(tracks) { Owner = this };
            SetAnalysisBusy(false);
            if (dialog.ShowDialog() != true || dialog.Selection is null) return;
            var confirmation = MessageBox.Show($"{dialog.Selection.Positions.Count} subtitle track(s) will be extracted from {selected.Count} video(s). Original videos will not be changed. Continue?", "Confirm extraction", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes) return;
            SetAnalysisBusy(true); ActivityText.Text = "Extracting subtitles…";
            var startInfo = NewBridgeStartInfo(script, "-BridgeExtractSubtitles", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            AddIntegerArrayArgument(startInfo, "-BridgeSubtitlePosition", dialog.Selection.Positions);
            if (dialog.Selection.ConvertToSrt) startInfo.ArgumentList.Add("-BridgeConvertSubtitlesToSrt");
            startInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) startInfo.ArgumentList.Add(filePath);
            var result = await RunBridgeAsync<SubtitleResponse>(startInfo);
            if (!string.IsNullOrWhiteSpace(result.Error)) throw new InvalidOperationException(result.Error);
            ActivityText.Text = $"Extraction completed: {result.Completed} subtitle file(s) were created beside the videos.";
        }
        catch (Exception ex) { ActivityText.Text = $"Subtitles could not be extracted: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private void SetAnalysisBusy(bool busy)
    {
        AnalyzeButton.IsEnabled = !busy;
        UpdateConversionAvailability();
        ConvertButton.IsEnabled = !busy && ConvertButton.IsEnabled;
        if (ActionButtons is not null) ActionButtons.IsEnabled = !busy;
        AnalysisProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CancelConversion_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_conversionCancelSignalPath)) return;
        File.WriteAllText(_conversionCancelSignalPath, "cancel");
        CancelConversionButton.IsEnabled = false;
        ActivityText.Text = "Cancellation requested. The active partial _fixed output will be removed; completed outputs are kept.";
    }

    private void OpenOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedFolder) || !Directory.Exists(_selectedFolder)) return;
        Process.Start(new ProcessStartInfo(_selectedFolder) { UseShellExecute = true });
    }

    private void ConversionProgressTimer_Tick(object? sender, EventArgs e)
    {
        try { if (string.IsNullOrWhiteSpace(_conversionProgressPath) || !File.Exists(_conversionProgressPath)) return; var progress = JsonSerializer.Deserialize<ConversionProgress>(File.ReadAllText(_conversionProgressPath)); if (progress is null || progress.Total <= 0) return; var completedUnits = (progress.Index - 1) + (progress.FilePercent / 100d); AnalysisProgress.Value = completedUnits / progress.Total * 100d; var eta = completedUnits > 0 ? TimeSpan.FromSeconds((DateTimeOffset.Now - _conversionStartedAt).TotalSeconds / completedUnits * (progress.Total - completedUnits)) : TimeSpan.Zero; var etaText = completedUnits > 0 ? $" · ETA {FormatEta(eta)}" : " · calculating ETA…"; ActivityText.Text = $"Working on {progress.Index} of {progress.Total}: {Path.GetFileName(progress.Path)} ({progress.FilePercent}%){etaText}"; } catch { }
    }

    private static string FormatEta(TimeSpan eta) => eta.TotalHours >= 1 ? $"{(int)eta.TotalHours}h {eta.Minutes}m" : eta.TotalMinutes >= 1 ? $"{(int)eta.TotalMinutes}m {eta.Seconds}s" : $"{Math.Max(0, (int)eta.TotalSeconds)}s";

    private static async Task<ConversionResponse> RunLegacyConversionAsync(string script, string folder, string profileId, bool includeSubfolders, IEnumerable<string> filePaths, string? manualConversionType = null, string? cancelSignalPath = null, string? progressPath = null)
    {
        var startInfo = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(script);
        startInfo.ArgumentList.Add("-BridgeConvert");
        startInfo.ArgumentList.Add("-Carpeta");
        startInfo.ArgumentList.Add(folder);
        startInfo.ArgumentList.Add("-TVProfileId");
        startInfo.ArgumentList.Add(profileId);
        if (!includeSubfolders) startInfo.ArgumentList.Add("-NoSubfolders");
        if (!string.IsNullOrWhiteSpace(manualConversionType)) { startInfo.ArgumentList.Add("-BridgeConversionType"); startInfo.ArgumentList.Add(manualConversionType); }
        if (!string.IsNullOrWhiteSpace(cancelSignalPath)) { startInfo.ArgumentList.Add("-BridgeCancelSignalPath"); startInfo.ArgumentList.Add(cancelSignalPath); }
        if (!string.IsNullOrWhiteSpace(progressPath)) { startInfo.ArgumentList.Add("-BridgeProgressPath"); startInfo.ArgumentList.Add(progressPath); }
        startInfo.ArgumentList.Add("-BridgeFilePath");
        foreach (var filePath in filePaths) startInfo.ArgumentList.Add(filePath);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The local conversion process could not be started.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await outputTask;
        var errors = await errorTask;
        if (string.IsNullOrWhiteSpace(output)) throw new InvalidOperationException(string.IsNullOrWhiteSpace(errors) ? "The local conversion process returned no response." : errors.Trim());
        return JsonSerializer.Deserialize<ConversionResponse>(output, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidOperationException("La respuesta del motor no es válida.");
    }

    private static async Task<TrackInspectionResponse> RunTrackInspectionAsync(string script, string folder, string profileId, bool includeSubfolders, string filePath)
    {
        var startInfo = NewBridgeStartInfo(script, "-BridgeInspectTracks", folder, profileId, includeSubfolders);
        startInfo.ArgumentList.Add("-BridgeFilePath"); startInfo.ArgumentList.Add(filePath);
        return await RunBridgeAsync<TrackInspectionResponse>(startInfo);
    }

    private async Task<ConversionResponse> RunTrackApplyAsync(string script, string folder, string profileId, bool includeSubfolders, IEnumerable<string> filePaths, TrackSelection selection)
    {
        var startInfo = NewBridgeStartInfo(script, "-BridgeApplyTracks", folder, profileId, includeSubfolders);
        AddIntegerArrayArgument(startInfo, "-BridgeVideoPosition", selection.VideoPositions);
        AddIntegerArrayArgument(startInfo, "-BridgeAudioPosition", selection.AudioPositions);
        AddIntegerArrayArgument(startInfo, "-BridgeSubtitlePosition", selection.SubtitlePositions);
        if (selection.ConvertAudio) startInfo.ArgumentList.Add("-BridgeConvertAudio");
        if (selection.ConvertVideo) startInfo.ArgumentList.Add("-BridgeConvertVideo");
        startInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in filePaths) startInfo.ArgumentList.Add(filePath);
        return await RunBridgeWithTaskProgressAsync<ConversionResponse>(startInfo);
    }

    private static ProcessStartInfo NewBridgeStartInfo(string script, string bridgeCommand, string folder, string profileId, bool includeSubfolders)
    {
        var startInfo = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        startInfo.ArgumentList.Add("-NoProfile"); startInfo.ArgumentList.Add("-ExecutionPolicy"); startInfo.ArgumentList.Add("Bypass"); startInfo.ArgumentList.Add("-File"); startInfo.ArgumentList.Add(script); startInfo.ArgumentList.Add(bridgeCommand); startInfo.ArgumentList.Add("-Carpeta"); startInfo.ArgumentList.Add(folder); startInfo.ArgumentList.Add("-TVProfileId"); startInfo.ArgumentList.Add(profileId);
        if (!includeSubfolders) startInfo.ArgumentList.Add("-NoSubfolders");
        return startInfo;
    }

    private static void AddIntegerArrayArgument(ProcessStartInfo startInfo, string name, IEnumerable<int> positions)
    {
        var values = positions.ToList(); if (values.Count == 0) return;
        startInfo.ArgumentList.Add(name); foreach (var value in values) startInfo.ArgumentList.Add(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static async Task<T> RunBridgeAsync<T>(ProcessStartInfo startInfo) where T : class
    {
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The local media process could not be started.");
        var outputTask = process.StandardOutput.ReadToEndAsync(); var errorTask = process.StandardError.ReadToEndAsync(); await process.WaitForExitAsync();
        var output = await outputTask; var errors = await errorTask;
        if (string.IsNullOrWhiteSpace(output)) throw new InvalidOperationException(string.IsNullOrWhiteSpace(errors) ? "The local media process returned no response." : errors.Trim());
        return JsonSerializer.Deserialize<T>(output, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidOperationException("The local media response was invalid.");
    }

    private async Task<T> RunBridgeWithTaskProgressAsync<T>(ProcessStartInfo startInfo) where T : class
    {
        _conversionCancelSignalPath = Path.Combine(Path.GetTempPath(), $"FixMyVid_cancel_{Guid.NewGuid():N}.signal");
        _conversionProgressPath = Path.Combine(Path.GetTempPath(), $"FixMyVid_progress_{Guid.NewGuid():N}.json");
        _conversionStartedAt = DateTimeOffset.Now;
        startInfo.ArgumentList.Add("-BridgeCancelSignalPath"); startInfo.ArgumentList.Add(_conversionCancelSignalPath);
        startInfo.ArgumentList.Add("-BridgeProgressPath"); startInfo.ArgumentList.Add(_conversionProgressPath);
        CancelConversionButton.Content = "Cancel task";
        CancelConversionButton.Visibility = Visibility.Visible;
        CancelConversionButton.IsEnabled = true;
        AnalysisProgress.IsIndeterminate = false;
        AnalysisProgress.Value = 0;
        _conversionProgressTimer.Start();
        try
        {
            return await RunBridgeAsync<T>(startInfo);
        }
        finally
        {
            _conversionProgressTimer.Stop();
            if (!string.IsNullOrWhiteSpace(_conversionCancelSignalPath) && File.Exists(_conversionCancelSignalPath)) File.Delete(_conversionCancelSignalPath);
            if (!string.IsNullOrWhiteSpace(_conversionProgressPath) && File.Exists(_conversionProgressPath)) File.Delete(_conversionProgressPath);
            _conversionCancelSignalPath = null;
            _conversionProgressPath = null;
            AnalysisProgress.IsIndeterminate = true;
            CancelConversionButton.Content = "Cancel";
            CancelConversionButton.Visibility = Visibility.Collapsed;
        }
    }

    private void Library_Click(object sender, RoutedEventArgs e) => ActivityText.Text = "Library: choose a folder and run the real analysis from this application.";

    private async void Conversion_Click(object sender, RoutedEventArgs e)
    {
        if (_allResults.Count == 0)
        {
            ActivityText.Text = "Analyze a folder first. The application will calculate a safe action for each file.";
            return;
        }
        var selected = GetActionSelection();
        if (selected.Count == 0)
        {
            ActivityText.Text = "Select one or more files in the table. The Recommended action column and details panel show exactly what will happen.";
            FilesGrid.Focus();
            return;
        }
        var dialog = new ConversionOptionsWindow { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var targets = string.IsNullOrWhiteSpace(dialog.ConversionType) ? selected.Where(item => item.HasSafeAutomaticConversion).ToList() : selected;
        if (targets.Count == 0) { ActivityText.Text = "There is no automatic recommended action for those files. Choose a manual action or use Media tracks."; return; }
        if (dialog.PreviewOnly) { await PreviewConversionAsync(targets, dialog.ConversionType); return; }
        await ConvertSelectedAsync(targets, dialog.ConversionType);
    }

    private async Task PreviewConversionAsync(List<AnalysisItem> selected, string? manualConversionType)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Preparing the FFmpeg plan preview…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var startInfo = NewBridgeStartInfo(script, "-BridgePreviewConvert", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            if (!string.IsNullOrWhiteSpace(manualConversionType)) { startInfo.ArgumentList.Add("-BridgeConversionType"); startInfo.ArgumentList.Add(manualConversionType); }
            startInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var path in selected.Select(item => item.FilePath)) startInfo.ArgumentList.Add(path);
            var preview = await RunBridgeAsync<ConversionPreviewResponse>(startInfo);
            if (!string.IsNullOrWhiteSpace(preview.Error)) throw new InvalidOperationException(preview.Error);
            SetAnalysisBusy(false);
            new ConversionPreviewWindow(preview.Plans ?? []) { Owner = this }.ShowDialog();
            ActivityText.Text = "Preview generated. No command was run.";
        }
        catch (Exception ex) { ActivityText.Text = $"The preview could not be generated: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null) { ActivityText.Text = "The Settings engine was not found."; return; }
        try
        {
            ActivityText.Text = "Loading settings and tool diagnostics…";
            var folder = _selectedFolder ?? Directory.GetCurrentDirectory();
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var info = await RunBridgeAsync<SettingsBridgeResponse>(NewBridgeStartInfo(script, "-BridgeGetSettings", folder, profileId, IncludeSubfoldersCheck.IsChecked == true));
            if (!string.IsNullOrWhiteSpace(info.Error)) throw new InvalidOperationException(info.Error);
            var dialog = new SettingsWindow(new SettingsInfo(info.FfmpegPath, info.FfprobePath, info.FfmpegDetected, info.FfprobeDetected, info.HasOpenSubtitlesApiKey, info.HasTmdbApiKey, info.HasTheTvdbApiKey, info.HasTheTvdbSubscriberPin, info.HasOmdbApiKey, info.PostConversionValidation)) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.Update is null) { ActivityText.Text = "Settings unchanged."; return; }
            var saveInfo = NewBridgeStartInfo(script, "-BridgeSaveSettings", folder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            saveInfo.ArgumentList.Add("-BridgeFfmpegPath"); saveInfo.ArgumentList.Add(dialog.Update.FfmpegPath);
            saveInfo.ArgumentList.Add("-BridgeFfprobePath"); saveInfo.ArgumentList.Add(dialog.Update.FfprobePath);
            saveInfo.ArgumentList.Add("-BridgeSetPostConversionValidation"); saveInfo.ArgumentList.Add("-BridgePostConversionValidation"); saveInfo.ArgumentList.Add(dialog.Update.PostConversionValidation ? "true" : "false");
            if (dialog.Update.ClearOpenSubtitlesApiKey) saveInfo.ArgumentList.Add("-BridgeClearOpenSubtitlesApiKey");
            else if (!string.IsNullOrWhiteSpace(dialog.Update.OpenSubtitlesApiKey)) { saveInfo.ArgumentList.Add("-BridgeSetOpenSubtitlesApiKey"); saveInfo.ArgumentList.Add("-BridgeOpenSubtitlesApiKey"); saveInfo.ArgumentList.Add(dialog.Update.OpenSubtitlesApiKey); }
            if (!string.IsNullOrWhiteSpace(dialog.Update.TmdbApiKey)) { saveInfo.ArgumentList.Add("-BridgeSetTmdbApiKey"); saveInfo.ArgumentList.Add("-BridgeTmdbApiKey"); saveInfo.ArgumentList.Add(dialog.Update.TmdbApiKey); }
            if (!string.IsNullOrWhiteSpace(dialog.Update.TheTvdbApiKey)) { saveInfo.ArgumentList.Add("-BridgeSetTheTvdbApiKey"); saveInfo.ArgumentList.Add("-BridgeTheTvdbApiKey"); saveInfo.ArgumentList.Add(dialog.Update.TheTvdbApiKey); }
            if (!string.IsNullOrWhiteSpace(dialog.Update.TheTvdbSubscriberPin)) { saveInfo.ArgumentList.Add("-BridgeSetTheTvdbSubscriberPin"); saveInfo.ArgumentList.Add("-BridgeTheTvdbSubscriberPin"); saveInfo.ArgumentList.Add(dialog.Update.TheTvdbSubscriberPin); }
            if (!string.IsNullOrWhiteSpace(dialog.Update.OmdbApiKey)) { saveInfo.ArgumentList.Add("-BridgeSetOmdbApiKey"); saveInfo.ArgumentList.Add("-BridgeOmdbApiKey"); saveInfo.ArgumentList.Add(dialog.Update.OmdbApiKey); }
            var saved = await RunBridgeAsync<SettingsBridgeResponse>(saveInfo);
            if (!string.IsNullOrWhiteSpace(saved.Error)) throw new InvalidOperationException(saved.Error);
            ActivityText.Text = "Settings saved for this Windows user.";
        }
        catch (Exception ex) { ActivityText.Text = $"Settings could not be saved: {ex.Message}"; }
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

    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetActionSelection();
        if (selected.Count == 0) { ActivityText.Text = "Select one or more analyzed episodes to rename."; return; }
        var suggestedName = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(selected[0].FilePath), "(?i)[ ._-]*(s\\d{1,2}[ ._-]*e\\d{1,3}|\\d{1,2}x\\d{1,3}).*$", "").Replace('.', ' ').Replace('_', ' ').Trim();
        var optionsDialog = new ManualRenameWindow(string.IsNullOrWhiteSpace(suggestedName) ? "Serie" : suggestedName) { Owner = this };
        if (optionsDialog.ShowDialog() != true || optionsDialog.Options is null) return;
        if (optionsDialog.Options.Mode == RenameMode.Online) { await RenameWithOnlineProviderAsync(selected, optionsDialog.Options); return; }
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = "Creando vista previa de renombrado…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var previewInfo = NewBridgeStartInfo(script, "-BridgePreviewManualRename", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            previewInfo.ArgumentList.Add("-BridgeSeriesName"); previewInfo.ArgumentList.Add(optionsDialog.Options.SeriesName);
            previewInfo.ArgumentList.Add("-BridgeRenameFormat"); previewInfo.ArgumentList.Add(optionsDialog.Options.Format);
            previewInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) previewInfo.ArgumentList.Add(filePath);
            var preview = await RunBridgeAsync<RenamePreviewResponse>(previewInfo);
            if (!string.IsNullOrWhiteSpace(preview.Error)) throw new InvalidOperationException(preview.Error);
            var entries = preview.Entries ?? [];
            SetAnalysisBusy(false);
            var previewDialog = new RenamePreviewWindow(entries) { Owner = this };
            if (previewDialog.ShowDialog() != true) { ActivityText.Text = "Renombrado cancelado: no se modificó ningún archivo."; return; }
            if (!entries.Any(entry => entry.Status == "Ready")) { ActivityText.Text = "No había nombres seguros para aplicar."; return; }
            var confirmation = MessageBox.Show("Solo se cambiarán los nombres marcados como listos. El vídeo no se recodifica y ningún archivo existente se sobrescribirá. ¿Continuar?", "Confirmar renombrado", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes) return;
            SetAnalysisBusy(true); ActivityText.Text = "Renombrando archivos…";
            var applyInfo = NewBridgeStartInfo(script, "-BridgeApplyManualRename", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            applyInfo.ArgumentList.Add("-BridgeSeriesName"); applyInfo.ArgumentList.Add(optionsDialog.Options.SeriesName);
            applyInfo.ArgumentList.Add("-BridgeRenameFormat"); applyInfo.ArgumentList.Add(optionsDialog.Options.Format);
            applyInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var filePath in selected.Select(item => item.FilePath)) applyInfo.ArgumentList.Add(filePath);
            var applied = await RunBridgeAsync<RenameApplyResponse>(applyInfo);
            if (!string.IsNullOrWhiteSpace(applied.Error)) throw new InvalidOperationException(applied.Error);
            ActivityText.Text = $"Rename completed: {applied.Renamed} media file(s) and {applied.SidecarsRenamed} matching sidecar file(s). Analyze again to refresh the list.";
        }
        catch (Exception ex) { ActivityText.Text = $"No se han podido renombrar los episodios: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private async Task RenameWithOnlineProviderAsync(List<AnalysisItem> selected, ManualRenameOptions options)
    {
        var script = LocateLegacyFile("analizar_pelis_mejorado.ps1");
        if (script is null || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        try
        {
            SetAnalysisBusy(true); ActivityText.Text = $"Buscando la serie en {options.Provider}…";
            var profileId = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var searchInfo = NewBridgeStartInfo(script, "-BridgeSearchOnlineSeries", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            searchInfo.ArgumentList.Add("-BridgeRenameProvider"); searchInfo.ArgumentList.Add(options.Provider);
            searchInfo.ArgumentList.Add("-BridgeSeriesName"); searchInfo.ArgumentList.Add(options.SeriesName);
            var search = await RunBridgeAsync<TvmazeSearchResponse>(searchInfo);
            if (!string.IsNullOrWhiteSpace(search.Error)) throw new InvalidOperationException(search.Error);
            var shows = search.Shows ?? [];
            if (shows.Count == 0) { ActivityText.Text = $"{options.Provider} no encontró resultados. Puedes volver a usar el formato manual."; return; }
            SetAnalysisBusy(false);
            var picker = new TvmazeShowPickerWindow(shows, options.Provider) { Owner = this };
            if (picker.ShowDialog() != true || picker.SelectedShow is null) return;
            SetAnalysisBusy(true); ActivityText.Text = $"Cargando títulos de episodio desde {options.Provider}…";
            var previewInfo = NewBridgeStartInfo(script, "-BridgePreviewOnlineRename", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            previewInfo.ArgumentList.Add("-BridgeRenameProvider"); previewInfo.ArgumentList.Add(options.Provider);
            previewInfo.ArgumentList.Add("-BridgeProviderShowId"); previewInfo.ArgumentList.Add(picker.SelectedShow.Id);
            previewInfo.ArgumentList.Add("-BridgeSeriesName"); previewInfo.ArgumentList.Add(picker.SelectedShow.Name);
            previewInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var path in selected.Select(item => item.FilePath)) previewInfo.ArgumentList.Add(path);
            var preview = await RunBridgeAsync<RenamePreviewResponse>(previewInfo);
            if (!string.IsNullOrWhiteSpace(preview.Error)) throw new InvalidOperationException(preview.Error);
            var entries = preview.Entries ?? [];
            SetAnalysisBusy(false);
            var previewDialog = new RenamePreviewWindow(entries) { Owner = this };
            if (previewDialog.ShowDialog() != true || !entries.Any(entry => entry.Status == "Ready")) return;
            var attribution = options.Provider == "TVmaze" ? " TVmaze se usa con atribución CC BY-SA." : "";
            var confirmation = MessageBox.Show($"Se aplicarán únicamente los nombres listos de la vista previa.{attribution} ¿Continuar?", $"Confirmar renombrado {options.Provider}", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes) return;
            SetAnalysisBusy(true); ActivityText.Text = $"Renombrando episodios con títulos de {options.Provider}…";
            var applyInfo = NewBridgeStartInfo(script, "-BridgeApplyOnlineRename", _selectedFolder, profileId, IncludeSubfoldersCheck.IsChecked == true);
            applyInfo.ArgumentList.Add("-BridgeRenameProvider"); applyInfo.ArgumentList.Add(options.Provider);
            applyInfo.ArgumentList.Add("-BridgeProviderShowId"); applyInfo.ArgumentList.Add(picker.SelectedShow.Id);
            applyInfo.ArgumentList.Add("-BridgeSeriesName"); applyInfo.ArgumentList.Add(picker.SelectedShow.Name);
            applyInfo.ArgumentList.Add("-BridgeFilePath"); foreach (var path in selected.Select(item => item.FilePath)) applyInfo.ArgumentList.Add(path);
            var applied = await RunBridgeAsync<RenameApplyResponse>(applyInfo);
            if (!string.IsNullOrWhiteSpace(applied.Error)) throw new InvalidOperationException(applied.Error);
            ActivityText.Text = $"Rename with {options.Provider} completed: {applied.Renamed} media file(s) and {applied.SidecarsRenamed} matching sidecar file(s). Analyze again to refresh the list.";
        }
        catch (Exception ex) { ActivityText.Text = $"No se ha podido usar {options.Provider} para renombrar: {ex.Message}"; }
        finally { SetAnalysisBusy(false); UpdateConversionAvailability(); }
    }

    private void UnavailableFeature_Click(object sender, RoutedEventArgs e)
    {
        var feature = (sender as System.Windows.Controls.Button)?.Content?.ToString() ?? "Esta función";
        ActivityText.Text = $"{feature} todavía no tiene pantalla WPF. El respaldo solo se abre desde «Abrir respaldo legacy».";
        MessageBox.Show($"{feature} aún está pendiente de migrar a WPF. No abriré otra aplicación automáticamente; puedes usar «Abrir respaldo legacy» si lo necesitas mientras se completa.", "Migración en curso", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void LaunchLegacy_Click(object sender, RoutedEventArgs e)
    {
        LaunchLegacy();
    }

    private void LaunchLegacy()
    {
        var executable = LocateLegacyFile("FixMyVid.exe");
        if (executable is null)
        {
            MessageBox.Show("No se ha encontrado el respaldo en FixMyVid.Legacy.", "Respaldo no encontrado", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true });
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

    private sealed record ProfileOption(string Id, string Name, string Brand);
    private sealed record UiPreferences(string? ProfileId);
    private sealed class AnalysisResponse { public string? Error { get; set; } public string? ProfileName { get; set; } public List<AnalysisItem>? Items { get; set; } }
    private sealed class ConversionResponse { public string? Error { get; set; } public int Converted { get; set; } }
    private sealed class ConversionPreviewResponse { public string? Error { get; set; } public List<ConversionPlanItem>? Plans { get; set; } }
    private sealed class ConversionProgress { public int Index { get; set; } public int Total { get; set; } public string Path { get; set; } = ""; public int FilePercent { get; set; } }
    private sealed class TrackInspectionResponse { public string? Error { get; set; } public List<TrackBridgeItem>? Items { get; set; } }
    private sealed class TrackBridgeItem { public string Type { get; set; } = ""; public int Position { get; set; } public string Label { get; set; } = ""; }
    private sealed class SubtitleResponse { public string? Error { get; set; } public int Completed { get; set; } }
    private sealed class BatchSubtitleResponse { public string? Error { get; set; } public int Completed { get; set; } public int Skipped { get; set; } }
    private sealed class BatchMatchResponse { public string? Error { get; set; } public List<BatchMatchItem>? Matches { get; set; } }
    private sealed class BatchMatchItem { public string FilePath { get; set; } = ""; public string RelativePath { get; set; } = ""; public string SrtPath { get; set; } = ""; public string Status { get; set; } = ""; public string? EpisodeKey { get; set; } }
    private sealed class SettingsBridgeResponse { public string? Error { get; set; } public string FfmpegPath { get; set; } = "ffmpeg"; public string FfprobePath { get; set; } = "ffprobe"; public string FfmpegDetected { get; set; } = ""; public string FfprobeDetected { get; set; } = ""; public bool HasOpenSubtitlesApiKey { get; set; } public bool HasTmdbApiKey { get; set; } public bool HasTheTvdbApiKey { get; set; } public bool HasTheTvdbSubscriberPin { get; set; } public bool HasOmdbApiKey { get; set; } public bool PostConversionValidation { get; set; } }
    private sealed class OpenSubtitlesSearchResponse { public string? Error { get; set; } public List<OpenSubtitleResult>? Results { get; set; } }
    private sealed class OpenSubtitlesDownloadResponse { public string? Error { get; set; } public string OutputPath { get; set; } = ""; }
    private sealed class RenamePreviewResponse { public string? Error { get; set; } public List<RenamePreviewEntry>? Entries { get; set; } }
    private sealed class RenameApplyResponse { public string? Error { get; set; } public int Renamed { get; set; } public int SidecarsRenamed { get; set; } }
    private sealed class TvmazeSearchResponse { public string? Error { get; set; } public List<TvmazeShow>? Shows { get; set; } }
    private sealed class AnalysisItem
    {
        public string FilePath { get; set; } = "";
        public string RelativePath { get; set; } = "";
        public string Container { get; set; } = "";
        public string VideoCodec { get; set; } = "";
        public string Resolution { get; set; } = "";
        public string AudioCodecs { get; set; } = "";
        public string SubtitleCodecs { get; set; } = "";
        public string Status { get; set; } = "";
        public List<string> Reasons { get; set; } = [];
        public string Action { get; set; } = "";
        public string SelectedConversionType { get; set; } = "";
        public bool SelectedForAction { get; set; }
        public string VideoSummary => string.IsNullOrWhiteSpace(Resolution) ? VideoCodec.ToUpperInvariant() : $"{VideoCodec.ToUpperInvariant()} · {Resolution}";
        public string MediaSummary => new[] { AudioCodecs, SubtitleCodecs }.Where(value => !string.IsNullOrWhiteSpace(value)).DefaultIfEmpty("—").Aggregate((left, right) => $"{left} · {right}");
        public string DisplayStatus => Status switch { "OK" => "Compatible", "REVISAR" => "Review", "ERROR" => "Error", _ => Status };
        public bool HasSafeAutomaticConversion => !string.IsNullOrWhiteSpace(SelectedConversionType) && SelectedConversionType != "NONE";
    }
}
