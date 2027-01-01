using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class LanguageTools
{
    internal sealed record Rules(string Audio, string Subs, int Kind, bool ExcludeSdh, bool Srt, bool Ac, bool Hdr, bool Profile);
    internal string RuleFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FixMyVid", "language-presets.json");
    Dictionary<string, Rules> presets = new();
    WorkflowQueue? queue;
    string folder = "", profile = "";
    string? destination;
    bool recursive;
    static readonly Dictionary<string, string> Languages = new()
    {
        ["eng"] = "English",
        ["spa"] = "Spanish",
        ["cat"] = "Catalan",
        ["fra"] = "French",
        ["deu"] = "German",
        ["ita"] = "Italian",
        ["por"] = "Portuguese",
        ["jpn"] = "Japanese",
        ["kor"] = "Korean",
        ["zho"] = "Chinese",
        ["rus"] = "Russian",
        ["ara"] = "Arabic",
        ["nld"] = "Dutch",
        ["und"] = "Untagged"
    };
    void ConfigureLanguages()
    {
        foreach (var box in new[] { AudioMenu, SubsMenu })
        {
            box.ItemsSource = Languages; box.DisplayMemberPath = "Value"; box.SelectedValuePath = "Key"; box.SelectedIndex = 0;
        }
    }
    internal void ConfigureBatch(WorkflowQueue? service, string source, string id, bool recurse, string? output)
    {
        queue = service; folder = source; profile = id; recursive = recurse; destination = string.IsNullOrWhiteSpace(output) ? null : output;
        ConfigureLanguages();
        BatchProfile.Text = "TV · " + profile + "   /   Queue destination · " + (destination ?? "Next to source");
        try
        {
            if (File.Exists(RuleFile)) presets = JsonSerializer.Deserialize<Dictionary<string, Rules>>(File.ReadAllText(RuleFile)) ?? new();
            SavedRules.ItemsSource = presets.Keys.Order().ToArray();
        }
        catch (Exception ex) { Status.Text = ex.Message; SavedRules.IsEnabled = false; }
    }
    void AddLanguage(object sender, RoutedEventArgs e)
    {
        bool audio = (string)((Button)sender).Tag == "audio";
        var field = audio ? Audio : Subs;
        if ((audio ? AudioMenu : SubsMenu).SelectedValue is string code)
            field.Text = string.Join(", ", field.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(t => t != "*").Append(code).Distinct(StringComparer.OrdinalIgnoreCase));
    }
    void AllLanguages(object sender, RoutedEventArgs e) => ((string)((Button)sender).Tag == "audio" ? Audio : Subs).Text = "*";
    void NoSubs(object sender, RoutedEventArgs e) => Subs.Clear();
    void SaveRules(object sender, RoutedEventArgs e) => StoreRule(false);
    void DeleteRules(object sender, RoutedEventArgs e) => StoreRule(true);
    void StoreRule(bool delete)
    {
        var name = delete ? SavedRules.SelectedItem as string ?? "" : RuleName.Text.Trim();
        if (!SavedRules.IsEnabled || name.Length == 0) { Status.Text = "Enter a preset name."; return; }
        if (presets.ContainsKey(name) && MessageBox.Show(this, (delete ? "Delete " : "Replace ") + name + "?", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        var updated = new Dictionary<string, Rules>(presets);
        if (delete) updated.Remove(name);
        else updated[name] = new(Audio.Text, Subs.Text, SubKind.SelectedIndex, Sdh.IsChecked == true, Srt.IsChecked == true, Ac.IsChecked == true, Hdr.IsChecked == true, UseProfile.IsChecked == true);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RuleFile)!);
            var temp = RuleFile + Guid.NewGuid();
            File.WriteAllText(temp, JsonSerializer.Serialize(updated));
            File.Move(temp, RuleFile, true);
            presets = updated; SavedRules.ItemsSource = presets.Keys.Order().ToArray(); SavedRules.SelectedItem = delete ? null : name; RuleName.Text = delete ? "" : name;
            Status.Text = delete ? "Preset removed." : "Saved language rules for this user.";
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }
    void LoadRules(object sender, RoutedEventArgs e)
    {
        if (SavedRules.SelectedItem is not string key || !presets.TryGetValue(key, out var r)) { Status.Text = "Select a saved preset."; return; }
        RuleName.Text = key; Audio.Text = r.Audio; Subs.Text = r.Subs; SubKind.SelectedIndex = r.Kind; Sdh.IsChecked = r.ExcludeSdh;
        Srt.IsChecked = r.Srt; Ac.IsChecked = r.Ac; Hdr.IsChecked = r.Hdr; UseProfile.IsChecked = r.Profile;
        QueueBatch.IsEnabled = RunBatch.IsEnabled = false; ClearReport(); Status.Text = "Rules loaded. Review files to continue.";
    }
    internal static bool MatchesKind(LanguageTrack t, int kind, bool exclude) => kind switch
    {
        1 => !t.Forced && !t.Sdh,
        2 => t.Forced,
        3 => t.Sdh,
        _ => !exclude || !t.Sdh
    };
    internal static string ChooseAction(string recommendation, bool hdr, bool protectedRange, bool audio)
    {
        if (hdr) return "HDR10_SDR";
        if (recommendation is "VIDEO" or "VIDEO_NO_SUBS")
        {
            if (protectedRange) throw new InvalidDataException("Review HDR tone mapping first.");
            return "VIDEO";
        }
        if (audio && recommendation is "AUDIO" or "AUDIO_SUBS") return "AUDIO";
        return "REMUX_CONTAINER";
    }
    void QueueReviewed(object sender, RoutedEventArgs e)
    {
        if (queue == null || jobs.Count == 0) return;
        try
        {
            var plans = jobs.Select(job =>
            {
                if (!File.Exists(job.item.FilePath) || File.GetLastWriteTimeUtc(job.item.FilePath).Ticks != job.stamp) throw new IOException("Source changed. Review again.");
                var tracks = job.item.PendingTracks!;
                var text = tracks.Reviewed?.ToDictionary(k => k.Key, v => File.ReadAllText(v.Value));
                return new QueueRecipe(JobKind.Conversion, job.item.FilePath, folder, profile, recursive, Conversion: job.type, Destination: destination, Tracks: tracks with { Reviewed = null }, ReviewedText: text);
            }).ToArray();
            queue.Add(plans); DialogResult = true;
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }
}