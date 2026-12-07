using System.Windows;
using System.Windows.Controls;
using FixMyVid.Next;

internal static partial class Program
{
    private static RestorationWindow RestorationGuideWorkflow()
    {
        var engine = new RestorationEngine("ffmpeg", "ffprobe");
        var source = new RestorationMedia(3000, 720, 304, 720d / 304, "25/1", "progressive", "", "", "",
            false, false, [new(0, "#1 · MP3 · 2 ch", "")]);
        var window = new RestorationWindow("Ejemplo película.avi", engine, source);
        var goal = (ComboBox)window.FindName("GoalCombo");
        var title = (TextBlock)window.FindName("GuideTitle");
        var content = (ComboBox)window.FindName("ContentCombo");
        var methods = (ComboBox)window.FindName("ModeCombo");
        var custom = (FrameworkElement)window.FindName("MethodOptions");
        var sample = (Button)window.FindName("SampleButton");
        var format = (TextBlock)window.FindName("SourceFormatText");

        var expectedFilmMethod = RestorationTools.Find(RestorationMode.Dnn) is null ? "SPAN" : "ESPCN";
        Check(title.Text == $"Recommended · {expectedFilmMethod}" && custom.Visibility == Visibility.Collapsed &&
            sample.IsEnabled && format.Text == "AVI · 720 × 304 · 25 FPS · SDR",
            "The guide starts with a usable recommendation for a low-resolution AVI");
        goal.SelectedIndex = 1;
        Check(title.Text == "Recommended · Lanczos", "Fast upscale selects the CPU resize");
        var preCleanup = (ComboBox)window.FindName("PreCleanupCombo");
        var preCleanupOptions = (FrameworkElement)window.FindName("PreCleanupOptions");
        Check(preCleanup.SelectedIndex == 0 && preCleanup.Items.Count == 3 && preCleanupOptions.Visibility == Visibility.Visible,
            "The upscale dialog offers two optional pre-cleanup filters with Off as the default");
        var combine = (CheckBox)window.FindName("DoubleFpsCheck");
        combine.IsChecked = true;
        combine.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(((TextBlock)window.FindName("DimensionsText")).Text == "1920 × 810 · 25 → 50 FPS" && sample.IsEnabled,
            "The guide shows the output size and frame rate when RIFE is paired with upscale");
        combine.IsChecked = false;
        goal.SelectedIndex = 2;
        Check(title.Text == "Recommended · Real-ESRGAN", "The detail goal selects the film restoration model");
        goal.SelectedIndex = 3;
        Check(title.Text == "Recommended · RIFE" && ((TextBlock)window.FindName("InterpolationText")).Text == "720 × 304 · 25 → 50 FPS",
            "The motion goal selects RIFE and keeps the source resolution");
        goal.SelectedIndex = 0;
        content.SelectedIndex = 1;
        Check(title.Text == "Recommended · Anime4K", "Animation gets a recommendation for drawn lines");
        goal.SelectedIndex = 2;
        Check(title.Text == "Recommended · Real-CUGAN" && ((FrameworkElement)window.FindName("NoiseOptions")).Visibility == Visibility.Visible,
            "The animation cleanup goal exposes its noise controls");
        goal.SelectedIndex = 4;
        Check(title.Text == "Recommended · Picture cleanup" &&
            ((FrameworkElement)window.FindName("CleanupOptions")).Visibility == Visibility.Visible &&
            preCleanupOptions.Visibility == Visibility.Collapsed,
            "The 1× goal exposes picture cleanup at the current resolution");
        goal.SelectedIndex = 5;
        Check(custom.Visibility == Visibility.Visible && methods.Items.Count == 6 && title.Visibility == Visibility.Collapsed,
            "Manual mode exposes the full method list for that content");
        content.SelectedIndex = 0;
        methods.SelectedIndex = 3;
        Check(((FrameworkElement)window.FindName("DnnOptions")).Visibility == Visibility.Visible,
            "Manual ESPCN exposes its processing device");
        ((RadioButton)window.FindName("AudioTab")).IsChecked = true;
        goal.SelectedIndex = 0;
        Check(title.Text == "Recommended · RNNoise" && ((FrameworkElement)window.FindName("AudioOptions")).Visibility == Visibility.Visible &&
            preCleanupOptions.Visibility == Visibility.Collapsed,
            "Quick audio cleanup selects RNNoise and exposes the audio track");
        goal.SelectedIndex = 1;
        Check(title.Text == "Recommended · DeepFilterNet", "The stronger audio cleanup goal selects DeepFilterNet");
        ((RadioButton)window.FindName("VideoTab")).IsChecked = true;

        var cropCheck = (CheckBox)window.FindName("ApplyCropCheck");
        Check(cropCheck.IsChecked == false && !cropCheck.IsEnabled, "Restoration starts with the crop switched off");
        var cropWindow = new RestorationWindow("Bars.mkv", engine, source, cropOnly: true);
        Check(cropWindow.Title == "Crop black bars" && !((Button)cropWindow.FindName("StartButton")).IsEnabled &&
            ((FrameworkElement)cropWindow.FindName("CropOptions")).Visibility == Visibility.Visible,
            "Advanced crop conversion requires a detected and explicitly applied rectangle");
        cropWindow.Close();
        var singleConversion = new ConversionOptionsWindow();
        var batchConversion = new ConversionOptionsWindow(totalCount: 2);
        ComboBoxItem CropAction(ConversionOptionsWindow dialog) => ((ComboBox)dialog.FindName("ActionCombo"))
            .Items.Cast<ComboBoxItem>().Single(item => item.Tag?.ToString() == "CROP_BARS");
        Check(CropAction(singleConversion).Visibility == Visibility.Visible &&
            CropAction(batchConversion).Visibility == Visibility.Collapsed,
            "Advanced conversion offers bar cropping for one file at a time");
        singleConversion.Close();
        batchConversion.Close();

        var normalizeOptions = (ComboBox)window.FindName("LoudnessCombo");
        Check(normalizeOptions.SelectedIndex == 0 && normalizeOptions.Items.Count == 2,
            "Restoration defaults to copying audio and offers its source track for optional R128");
        var r128 = new RestorationWindow("Volume.mkv", engine, source, loudnessOnly: true);
        var chooseAudio = (ComboBox)r128.FindName("LoudnessCombo");
        var convertAudio = (Button)r128.FindName("StartButton");
        Check(!convertAudio.IsEnabled && ((Button)r128.FindName("SampleButton")).Visibility == Visibility.Collapsed,
            "Advanced R128 conversion waits for an explicit audio track choice");
        chooseAudio.SelectedIndex = 1;
        Check(convertAudio.IsEnabled, "An explicit track selection enables the R128 conversion");
        r128.Close();

        var hd = source with { Width = 1920, Height = 1080, Aspect = 16d / 9, Fps = "60/1" };
        var hdWindow = new RestorationWindow("HD.mkv", engine, hd);
        Check(((TextBlock)hdWindow.FindName("GuideTitle")).Text == "Recommended · SPAN" &&
            ((ComboBox)hdWindow.FindName("SizeCombo")).SelectedIndex == 2,
            "Full HD starts with a larger output target and the balanced HD method");
        ((ComboBox)hdWindow.FindName("GoalCombo")).SelectedIndex = 3;
        Check(!((Button)hdWindow.FindName("SampleButton")).IsEnabled &&
            ((TextBlock)hdWindow.FindName("InterpolationText")).Text.Contains("up to 30 FPS"),
            "The guide explains why RIFE is unavailable on a 60 FPS source");
        hdWindow.Close();
        var hdrWindow = new RestorationWindow("HDR.mkv", engine, hd with { Hdr = true, TenBit = true });
        Check(((RadioButton)hdrWindow.FindName("AudioTab")).IsChecked == true,
            "An HDR file initially offers audio restoration");
        ((RadioButton)hdrWindow.FindName("VideoTab")).IsChecked = true;
        Check(!((Button)hdrWindow.FindName("SampleButton")).IsEnabled &&
            ((TextBlock)hdrWindow.FindName("DescriptionText")).Text.Contains("verified HDR10"),
            "The guide explains unsupported HDR picture restoration");
        hdrWindow.Close();
        Check(((RadioButton)window.FindName("VideoTab")).IsChecked == true,
            "The video and audio choice belongs to the current restoration dialog");
        return window;
    }
}
