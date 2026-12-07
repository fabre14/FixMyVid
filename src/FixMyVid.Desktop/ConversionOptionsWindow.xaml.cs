using System.Windows;

namespace FixMyVid.Next;

public partial class ConversionOptionsWindow : Window
{
    public string? ConversionType { get; private set; }
    public bool PreviewOnly { get; private set; }
    public string DolbyQuality => (DolbyQualityCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "18";
    private readonly int _hdrCount;
    private readonly int _dvCount;
    private readonly int _totalCount;
    public ConversionOptionsWindow(bool hdr10Selection = false, bool containsHdr = false, int hdrCount = 1, int totalCount = 1, int dvCount = 0)
    {
        _hdrCount = hdr10Selection ? hdrCount : 0;
        _dvCount = dvCount;
        _totalCount = totalCount;
        InitializeComponent();
        foreach (System.Windows.Controls.ComboBoxItem item in ActionCombo.Items)
        {
            var type = item.Tag?.ToString();
            if (type is "CROP_BARS" or "NORMALIZE_R128" && totalCount != 1) item.Visibility = Visibility.Collapsed;
            if (type?.StartsWith("HDR10_SDR", StringComparison.Ordinal) == true && !hdr10Selection) item.Visibility = Visibility.Collapsed;
            if (dvCount == 0 && type is "DOVI_HDR10" or "DOVI_SDR") item.Visibility = Visibility.Collapsed;
            if ((containsHdr || hdr10Selection || dvCount > 0) && type is "VIDEO" or "VIDEO_NO_SUBS") item.Visibility = Visibility.Collapsed;
            if (type == (dvCount > 0 ? "DOVI_HDR10" : hdr10Selection ? "HDR10_SDR_HEVC" : null)) ActionCombo.SelectedItem = item;
        }
        UpdateDescription();
    }
    private void ActionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdateDescription();
    private void UpdateDescription()
    {
        if (ActionDescription is null) return;
        var type = (ActionCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString();
        var specialized = type is "CROP_BARS" or "NORMALIZE_R128";
        if (PreviewButton is not null) PreviewButton.IsEnabled = !specialized;
        if (ContinueButton is not null) ContinueButton.Content = type switch
        {
            "CROP_BARS" => "Review crop",
            "NORMALIZE_R128" => "Choose audio tracks",
            _ => "Continue"
        };
        var dolby = type is "DOVI_HDR10" or "DOVI_SDR";
        if (DolbyQualityPanel is not null) DolbyQualityPanel.Visibility = dolby ? Visibility.Visible : Visibility.Collapsed;
        if (ScopeText is not null) ScopeText.Text = specialized ? "Applies to the selected video." : dolby
            ? $"Applies to {_dvCount} Dolby Vision file(s) out of {_totalCount} selected."
            : type?.StartsWith("HDR10_SDR", StringComparison.Ordinal) == true
            ? $"Applies to {_hdrCount} HDR10 file(s). {_totalCount - _hdrCount} other selected file(s) will remain unchanged. HDR is converted to SDR; resolution is retained unless you choose 1080p."
            : $"Selection: {_totalCount} file(s). Track and container actions copy the original video without quality loss; they do not correct dim HDR colors.";
        ActionDescription.Text = type switch
        {
            "DOVI_HDR10" => "Copies a verified HDR10 base layer when possible. Otherwise, processes the picture with Vulkan and encodes HEVC Main10 with NVIDIA. Keeps the original resolution, audio and subtitles. The command preview shows which method each file uses.",
            "DOVI_SDR" => "For purple colors or playback errors with Dolby Vision. Converts the picture to SDR BT.709 in HEVC Main10 at the original resolution and frame rate. Copies audio and subtitles into the MKV. Requires FFmpeg with libplacebo, Vulkan and NVIDIA HEVC encoding.",
            "HDR10_SDR_HEVC" => "For dim or washed-out HDR10 on a 4K TV: adjusts brightness and colors to SDR BT.709, keeping the original resolution, frame rate and 10-bit output. HEVC Main10 / CRF 18 favors detail and smooth gradients.\n\nCreates an MKV with AC3 audio (up to 5.1) and copied subtitles. Requires HEVC Main10 playback. Full CPU conversion can be slow; encoding is not lossless and SDR cannot retain the full HDR brightness range. Originals stay unchanged.",
            "HDR10_SDR" => "For HDR10 that looks dim or washed out: adjusts HDR brightness and wide-gamut colors to SDR BT.709. Keeps the original resolution (4K stays 4K). Creates an 8-bit H.264 MKV, converts all audio to AC3 (up to 5.1) and copies subtitles.\n\n4K H.264 playback depends on the TV model. If necessary, use the 1080p option. A full film can take a long time and significant disk space. Originals stay unchanged.",
            "HDR10_SDR_1080" => "Tone maps HDR10 to SDR BT.709 and fits the picture within 1920x1080 without stretching or enlarging it. Creates an 8-bit H.264 MKV, converts all audio to AC3 (up to 5.1) and copies subtitles.\n\nUse this if your playback device struggles with 4K H.264. This converts the full video; HDR highlights and 4K detail are reduced. Originals stay unchanged.",
            "VIDEO" or "VIDEO_NO_SUBS" => "For SDR sources. For HDR10 or Dolby Vision, choose the SDR conversion for the detected HDR format.",
            "CROP_BARS" => "Sample the picture for persistent black bars. Review the proposed rectangle and generate a sample or convert a cropped copy.",
            "NORMALIZE_R128" => "Measure and normalize one or all audio tracks to −23 LUFS. Creates an MKV with normalized audio and copies the video and other streams.",
            "REMUX_CONTAINER" => "Copies the video, audio and subtitles into a new container without re-encoding. Preserves original HDR and video quality exactly. Useful for container problems; it will not change HDR brightness or colors.",
            _ => "Every selected file is checked before conversion starts. Review the output paths and commands in the next window. Choose an SDR conversion to adjust HDR colors."
        };
    }
    private void Continue_Click(object sender, RoutedEventArgs e) { ConversionType = (ActionCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString(); DialogResult = true; }
    private void Preview_Click(object sender, RoutedEventArgs e) { ConversionType = (ActionCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString(); PreviewOnly = true; DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
