using System.Windows;

namespace FixMyVid.Next;

public partial class SubtitlesPanel : StudioToolPanel
{
    public SubtitleAction? Action { get; private set; }

    public SubtitlesPanel() => InitializeComponent();

    internal Func<string?, Task<bool>>? AccessKey { get; init; }

    private async void KeyPanel_Expanded(object sender, RoutedEventArgs e) => await UpdateKeyAsync(null);
    private async void SaveKey_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ApiKey.Password))
        {
            KeyStatus.Text = "Enter your personal API key.";
            return;
        }
        await UpdateKeyAsync(ApiKey.Password.Trim());
    }

    private async void RemoveKey_Click(object sender, RoutedEventArgs e) => await UpdateKeyAsync("");

    private async Task UpdateKeyAsync(string? value)
    {
        if (AccessKey is null) return;
        ApiKey.Clear();
        IsEnabled = false;
        KeyStatus.Text = "Checking key settings…";
        try
        {
            var configured = await AccessKey(value);
            RemoveKey.IsEnabled = configured;
            KeyStatus.Text = configured ? "Key saved for this Windows user. Enter a new key to replace it."
                : "No key configured. Saved keys are encrypted for this Windows user.";
        }
        catch (Exception)
        {
            // Provider or process errors may contain sensitive input.
            KeyStatus.Text = "Could not access the OpenSubtitles key. Check your Windows profile and try again.";
        }
        finally { IsEnabled = true; }
    }

    private void EmbedSingle_Click(object sender, RoutedEventArgs e) => Choose(SubtitleAction.EmbedSingle);
    private void EmbedBatch_Click(object sender, RoutedEventArgs e) => Choose(SubtitleAction.EmbedBatch);
    private void Extract_Click(object sender, RoutedEventArgs e) => Choose(SubtitleAction.Extract);
    private void SearchOpenSubtitles_Click(object sender, RoutedEventArgs e)
    {
        SearchLanguage = (SearchLanguageCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "en";
        Choose(SubtitleAction.SearchOpenSubtitles);
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Complete(false);
    private void Choose(SubtitleAction action) { Action = action; Complete(true); }
    public string SearchLanguage { get; private set; } = "en";
}

public enum SubtitleAction { EmbedSingle, EmbedBatch, Extract, SearchOpenSubtitles }
