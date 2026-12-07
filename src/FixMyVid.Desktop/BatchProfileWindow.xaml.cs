using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class BatchProfileWindow : Window
{
    private readonly List<SavedBatchProfile> _profiles;
    private bool _loading;

    public BatchProfileWindow()
    {
        InitializeComponent();
        _profiles = LoadProfiles();
        ProfileCombo.ItemsSource = _profiles;
        ProfileCombo.SelectedIndex = 0;
        UpdateSubtitleLanguageAvailability();
    }

    public BatchProfileSelection? Selection { get; private set; }

    private static string ProfilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FixMyVid", "batch-profiles.json");

    private static List<SavedBatchProfile> LoadProfiles()
    {
        var builtIn = new List<SavedBatchProfile>
        {
            new("Spanish — best audio, no subtitles", true, false, false, true, RemoveSubtitles: true),
            new("Spanish + English — best audio, no subtitles", true, true, false, true, RemoveSubtitles: true),
            new("Spanish — keep all tracks, no subtitles", true, false, false, false, RemoveSubtitles: true)
        };
        try
        {
            if (!File.Exists(ProfilePath)) return builtIn;
            var saved = JsonSerializer.Deserialize<List<SavedBatchProfile>>(File.ReadAllText(ProfilePath)) ?? [];
            return builtIn.Concat(saved.Where(profile => !string.IsNullOrWhiteSpace(profile.Name))).ToList();
        }
        catch { return builtIn; }
    }

    private void ProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ProfileCombo.SelectedItem is not SavedBatchProfile profile) return;
        _loading = true;
        SpanishCheck.IsChecked = profile.Spanish; EnglishCheck.IsChecked = profile.English; OtherAudioCheck.IsChecked = profile.OtherAudio;
        BestAudioCheck.IsChecked = profile.BestAudio; ConvertAudioCheck.IsChecked = profile.ConvertAudio;
        SubtitleSpanishCheck.IsChecked = profile.SubtitleSpanish; SubtitleEnglishCheck.IsChecked = profile.SubtitleEnglish; OtherSubtitleCheck.IsChecked = profile.OtherSubtitles;
        SubtitleModeCombo.SelectedIndex = profile.RemoveSubtitles ? 0 : profile.KeepAllSubtitles ? 2 : 1;
        UpdateSubtitleLanguageAvailability();
        _loading = false;
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        var name = SaveNameText.Text.Trim();
        if (string.IsNullOrWhiteSpace(name)) { MessageBox.Show("Enter a name to save this profile.", "Save profile", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (_profiles.Take(3).Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))) { MessageBox.Show("Choose a different name to keep the built-in profiles available.", "Save profile", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var profile = BuildProfile(name);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath)!);
            var custom = _profiles.Skip(3).Where(item => !string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)).Append(profile).ToList();
            File.WriteAllText(ProfilePath, JsonSerializer.Serialize(custom, new JsonSerializerOptions { WriteIndented = true }));
            _profiles.RemoveAll(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)); _profiles.Add(profile); ProfileCombo.Items.Refresh(); ProfileCombo.SelectedItem = profile;
            MessageBox.Show("Profile saved for this Windows user.", "Save profile", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Unable to save profile", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private SavedBatchProfile BuildProfile(string name)
    {
        var subtitleMode = SubtitleModeCombo.SelectedIndex;
        return new SavedBatchProfile(name, SpanishCheck.IsChecked == true, EnglishCheck.IsChecked == true, OtherAudioCheck.IsChecked == true, BestAudioCheck.IsChecked == true, subtitleMode == 0, subtitleMode == 2, SubtitleSpanishCheck.IsChecked == true, SubtitleEnglishCheck.IsChecked == true, OtherSubtitleCheck.IsChecked == true, ConvertAudioCheck.IsChecked == true);
    }
    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (SpanishCheck.IsChecked != true && EnglishCheck.IsChecked != true && OtherAudioCheck.IsChecked != true) { MessageBox.Show("Keep at least one audio language.", "Batch audio profile", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var profile = BuildProfile("");
        if (!profile.RemoveSubtitles && !profile.KeepAllSubtitles && !profile.SubtitleSpanish && !profile.SubtitleEnglish && !profile.OtherSubtitles) { MessageBox.Show("Choose at least one subtitle language, or use Remove all / Keep all.", "Batch audio profile", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        Selection = new BatchProfileSelection(profile.Spanish, profile.English, profile.OtherAudio, profile.BestAudio, profile.RemoveSubtitles, profile.KeepAllSubtitles, profile.SubtitleSpanish, profile.SubtitleEnglish, profile.OtherSubtitles, profile.ConvertAudio);
        DialogResult = true;
    }
    private void SubtitleModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSubtitleLanguageAvailability();
    private void UpdateSubtitleLanguageAvailability()
    {
        // SelectionChanged also fires during InitializeComponent, before the panel exists.
        if (SubtitleLanguagePanel is not null && SubtitleModeCombo is not null)
            SubtitleLanguagePanel.IsEnabled = SubtitleModeCombo.SelectedIndex == 1;
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed record SavedBatchProfile(string Name, bool Spanish, bool English, bool OtherAudio, bool BestAudio, bool RemoveSubtitles = true, bool KeepAllSubtitles = false, bool SubtitleSpanish = false, bool SubtitleEnglish = false, bool OtherSubtitles = false, bool ConvertAudio = false);
public sealed record BatchProfileSelection(bool Spanish, bool English, bool OtherAudio, bool BestAudio, bool RemoveSubtitles, bool KeepAllSubtitles, bool SubtitleSpanish, bool SubtitleEnglish, bool OtherSubtitles, bool ConvertAudio);
