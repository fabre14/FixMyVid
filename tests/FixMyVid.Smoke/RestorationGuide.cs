using System.Windows;
using System.Windows.Controls;
using FixMyVid.Next;

internal static partial class Program
{
    private static RestorationEditor RestorationGuideWorkflow()
    {
        var engine = new RestorationEngine("ffmpeg", "ffprobe");
        var source = new RestorationMedia(3000, 720, 304, 720d / 304, "25/1", "progressive", "", "", "",
            false, false, [new(0, "#1 · MP3 · 2 ch", "")]);
        var window = new RestorationEditor("Ejemplo película.avi", engine, source);
        var goal = (ComboBox)window.FindName("GoalCombo");
        var title = (TextBlock)window.FindName("GuideTitle");
        var content = (ComboBox)window.FindName("ContentCombo");
        var methods = (ComboBox)window.FindName("ModeCombo");
        var custom = (FrameworkElement)window.FindName("MethodOptions");
        var sample = (Button)window.FindName("SampleButton");
        var format = (TextBlock)window.FindName("SourceFormatText");

        var timeline = (Slider)window.FindName("SampleSlider");
        timeline.Value = 71;
        Check(((TextBlock)window.FindName("SampleRange")).Text == "00:01:11 – 00:01:31", "Preview slider identifies the selected twenty-second interval");
        timeline.Value = 2998;
        Check(((TextBlock)window.FindName("SampleRange")).Text == "00:49:58 – 00:50:00", "Preview interval ends at the video boundary");
        timeline.Value = 0;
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
        var cropWindow = new RestorationEditor("Bars.mkv", engine, source, cropOnly: true);
        Check(((Button)cropWindow.FindName("DetectCropButton")).IsEnabled && ((Expander)cropWindow.FindName("AdvancedPicture")).IsExpanded && !cropWindow.CanRun &&
            ((FrameworkElement)cropWindow.FindName("CropOptions")).Visibility == Visibility.Visible,
            "Advanced crop conversion requires a detected and explicitly applied rectangle");
        var singleConversion = new ConversionEditor();
        singleConversion.UpdateScope(ConversionScope.FromFiles([new AnalysisItem { AudioCodecs = "aac" }]));
        var batchConversion = new ConversionEditor();
        batchConversion.UpdateScope(ConversionScope.FromFiles([new AnalysisItem(), new AnalysisItem()]));
        ComboBoxItem CropAction(ConversionEditor dialog) => ((ComboBox)dialog.FindName("ActionCombo"))
            .Items.Cast<ComboBoxItem>().Single(item => item.Tag?.ToString() == "CROP_BARS");
        Check(CropAction(singleConversion).Visibility == Visibility.Visible &&
            CropAction(batchConversion).Visibility == Visibility.Collapsed,
            "Advanced conversion offers bar cropping for one file at a time");

        var normalizeOptions = (ComboBox)window.FindName("LoudnessCombo");
        Check(normalizeOptions.SelectedIndex == 0 && normalizeOptions.Items.Count == 2,
            "Restoration defaults to copying audio and offers its source track for optional R128");
        var r128 = new RestorationEditor("Volume.mkv", engine, source, loudnessOnly: true);
        var chooseAudio = (ComboBox)r128.FindName("LoudnessCombo");
        Check(!r128.CanRun && ((Button)r128.FindName("SampleButton")).Visibility == Visibility.Collapsed,
            "Advanced R128 conversion waits for an explicit audio track choice");
        chooseAudio.SelectedIndex = 1;
        Check(r128.CanRun, "An explicit track selection enables the R128 conversion");

        var hd = source with { Width = 1920, Height = 1080, Aspect = 16d / 9, Fps = "60/1" };
        var hdWindow = new RestorationEditor("HD.mkv", engine, hd);
        Check(((TextBlock)hdWindow.FindName("GuideTitle")).Text == "Recommended · SPAN" &&
            ((ComboBox)hdWindow.FindName("SizeCombo")).SelectedIndex == 2,
            "Full HD starts with a larger output target and the balanced HD method");
        ((ComboBox)hdWindow.FindName("GoalCombo")).SelectedIndex = 3;
        Check(!((Button)hdWindow.FindName("SampleButton")).IsEnabled &&
            ((TextBlock)hdWindow.FindName("InterpolationText")).Text.Contains("up to 30 FPS"),
            "The guide explains why RIFE is unavailable on a 60 FPS source");
        var hdrWindow = new RestorationEditor("HDR.mkv", engine, hd with { Hdr = true, TenBit = true });
        Check(((RadioButton)hdrWindow.FindName("AudioTab")).IsChecked == true,
            "An HDR file initially offers audio restoration");
        ((RadioButton)hdrWindow.FindName("VideoTab")).IsChecked = true;
        Check(!((Button)hdrWindow.FindName("SampleButton")).IsEnabled &&
            ((TextBlock)hdrWindow.FindName("DescriptionText")).Text.Contains("verified HDR10"),
            "The guide explains unsupported HDR picture restoration");
        Check(((RadioButton)window.FindName("VideoTab")).IsChecked == true,
            "The video and audio choice belongs to the current restoration editor");
        return window;
    }
}
