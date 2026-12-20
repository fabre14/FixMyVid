using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FixMyVid.Next;

internal static partial class Program
{
    private static void CompactEditorWorkflow(MainWindow main, RestorationEditor editor)
    {
        var root = (FrameworkElement)main.Content;
        var viewport = new Size(main.MinWidth - 16, main.MinHeight - 39);
        FrameworkElement Find(string name) => (FrameworkElement)editor.FindName(name);

        void Layout()
        {
            root.Measure(viewport);
            root.Arrange(new Rect(viewport));
            root.UpdateLayout();
            root.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            root.UpdateLayout();
        }

        bool Fits(FrameworkElement element)
        {
            if (element.RenderSize.Width <= 0 || element.RenderSize.Height <= 0) return false;
            var bounds = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
            return bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= viewport.Width && bounds.Bottom <= viewport.Height;
        }

        void Capture(string section)
        {
            var bitmap = new RenderTargetBitmap((int)viewport.Width, (int)viewport.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(work, $"Compact-{section}.png"));
            encoder.Save(stream);
        }

        Layout();
        var content = Find("ContentCombo").TranslatePoint(default, root);
        var goal = Find("GoalCombo").TranslatePoint(default, root);
        Check(goal.X > content.X && Math.Abs(goal.Y - content.Y) <= 1 &&
            Fits(Find("SampleSlider")) && Fits(Find("SampleButton")),
            "Setup uses two columns and keeps sample controls within the minimum-size studio");
        var host = (ContentControl)main.FindName("EditorHost");
        var sample = Find("SampleButton");
        Check(sample.TranslatePoint(new Point(0, sample.ActualHeight), host).Y <= host.ActualHeight,
            "The sample button stays entirely inside the panel at the minimum height");
        var advanced = (Expander)Find("AdvancedPicture");
        Check(!advanced.IsExpanded, "Encoding controls start folded away for a simple SDR video");
        var action = (Button)main.FindName("ConvertButton");
        var originalAction = action.TranslatePoint(default, root);
        Capture("Video");
        advanced.IsExpanded = true;
        Layout();
        Check(Fits(Find("FieldCombo")) && Fits(Find("DetectCropButton")) && Fits(Find("PreCleanupCombo")) &&
            Fits(Find("CodecCombo")) && Fits(Find("EncoderCombo")) && Fits((Button)main.FindName("ConvertButton")),
            "Video setup, picture and output fit together at the minimum window size");
        Capture("Advanced");

        ((RadioButton)Find("AudioTab")).IsChecked = true;
        Layout();
        Check(Find("EncoderOptions").Visibility == Visibility.Collapsed && Fits(Find("TrackCombo")) &&
            Fits(action) && originalAction == action.TranslatePoint(default, root), "Video and audio keep the primary action fixed");
        Capture("Audio");
        ((RadioButton)Find("VideoTab")).IsChecked = true;
        ((ComboBox)Find("GoalCombo")).SelectedIndex = 1;
    }
}
