using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using FixMyVid.Next;

internal static partial class Program
{
    private static void WorkspaceStateWorkflow()
    {
        var source = new RestorationMedia(60, 720, 480, 1.5, "25/1", "progressive", "bt709", "bt709", "bt709",
            false, false, [new(0, "Stereo", "spa"), new(1, "Surround", "eng")]);
        var sdr = new RestorationWorkspace("source.mkv", source);
        var pq = new RestorationWorkspace("source.mkv", source with
        {
            Hdr = true, TenBit = true, Matrix = "bt2020nc", Primaries = "bt2020", Transfer = "smpte2084", Range = "tv"
        });
        var mild = new RestorationOptions(DoubleFps: true, PreCleanup: PreCleanupMode.Noise);
        var keepHdr = pq.Evaluate(mild, dnnInstalled: false);
        var toneMap = pq.Evaluate(mild with { KeepHdr = false }, dnnInstalled: false);
        Check(keepHdr is { ShowPreCleanup: false, ShowDoubleFps: false, CanRun: true,
                Request: { PreserveHdr: true, DoubleFps: false, PreCleanup: PreCleanupMode.Off } } &&
            toneMap is { ShowPreCleanup: true, ShowDoubleFps: true, CanRun: true,
                Request: { ConvertHdr: true, DoubleFps: true, PreCleanup: PreCleanupMode.Noise } } &&
            !pq.Evaluate(mild with { Mode = RestorationMode.Span }, dnnInstalled: false).CanRun,
            "The restoration model separates Keep HDR10 from SDR cleanup and interpolation");

        var crop = new RestorationWorkspace("source.mkv", source, cropOnly: true)
        {
            DetectedCrop = new VideoCrop(640, 400, 40, 40)
        };
        var cropOff = crop.Evaluate(mild, dnnInstalled: false);
        var cropOn = crop.Evaluate(mild with { ApplyDetectedCrop = true }, dnnInstalled: false);
        Check(!cropOff.CanRun && cropOn is { CanRun: true, Request: { CropOnly: true, DoubleFps: false, PreCleanup: PreCleanupMode.Off } } &&
            cropOn.Request.Crop == crop.DetectedCrop,
            "The restoration model only exports a detected crop after opt-in");

        var normalize = new RestorationOptions(LoudnessTrack: 1);
        Check(sdr.GetLoudnessOptions().Select(track => track.Track).SequenceEqual(new int?[] { null, -1, 0, 1 }) &&
            sdr.Evaluate(normalize, dnnInstalled: false).Request?.NormalizeAudioTrack == 1 &&
            sdr.Evaluate(normalize, dnnInstalled: false, sample: 0).Request is { NormalizeAudioTrack: null } &&
            !sdr.Evaluate(normalize with { LoudnessTrack = 2 }, dnnInstalled: false).CanRun &&
            !sdr.Evaluate(normalize with { Mode = RestorationMode.RnNoise, Track = -1 }, dnnInstalled: false).CanRun,
            "The restoration model validates per-track loudness and excludes it from picture samples");

        Check(sdr.TryParseSampleStart("1,5", CultureInfo.GetCultureInfo("es-ES"), out var start) && start == 1.5 &&
            !sdr.TryParseSampleStart("60", CultureInfo.InvariantCulture, out _) &&
            !sdr.TryParseSampleStart("-1", CultureInfo.InvariantCulture, out _),
            "Sample start validation honors the user's decimal separator and source duration");

        var scope = new ConversionScope(1, 3, 1, ContainsHdr: true, AllHaveAudio: true, AllHaveSubtitles: false);
        Check(scope.DefaultAction == "DOVI_HDR10" && !scope.Offers("VIDEO") && !scope.Offers("CROP_BARS") &&
            !scope.Offers("NORMALIZE_R128") && scope.Describe("DOVI_HDR10") is { CanPreview: true, ShowDolbyQuality: true } &&
            (scope with { TotalCount = 1 }).Describe("NORMALIZE_R128") is { Available: true, CanPreview: false },
            "Conversion scope validates single-file and HDR actions");

        var complete = new AnalysisItem { AudioCodecs = "aac", SubtitleCodecs = "subrip" };
        var withoutSubs = new AnalysisItem { AudioCodecs = "ac3" };
        var mixed = ConversionScope.FromFiles([complete, withoutSubs]);
        Check(mixed.Offers("AUDIO") && mixed.Offers("VIDEO") && !mixed.Offers("AUDIO_SUBS") &&
            !mixed.Offers("SUBS") && !mixed.Offers("VIDEO_NO_SUBS") && ConversionScope.FromFiles([complete]).Offers("AUDIO_SUBS"),
            "A manual batch only offers track edits supported by every selected file");

        var focused = new AnalysisItem();
        var marked = new AnalysisItem { SelectedForAction = true };
        var error = new AnalysisItem { SelectedForAction = true, Status = "ERROR" };
        var library = new LibraryViewModel();
        library.Items.AddRange([focused, marked, error]);
        library.Filter(LibraryFilter.All, "", focused);
        Check(library.Selection(focused).Targets.Count == 0, "Unreadable marks block a partial batch");
        error.SelectedForAction = false;
        Check(library.Selection(focused).Targets.SequenceEqual([marked]), "Marks take precedence over focus");
        library.ClearMarks();
        Check(library.Selection(focused).Targets.SequenceEqual([focused]) && library.Selection(error).Targets.Count == 0,
            "Only readable focus can be used without marks");
        var visible = library.Visible;
        library.Filter(LibraryFilter.All, "  ", focused);
        Check(ReferenceEquals(visible, library.Visible), "Unchanged search results keep the bound collection");
        library.Filter(LibraryFilter.Errors, "", focused);
        Check(library.Selection(focused).Targets.Count == 0, "Filtered focus never leaks into actions");

        var video = new TrackOption(0, "Video");
        var audio = new TrackOption(2, "Audio");
        var subtitle = new TrackOption(3, "Subtitle") { IsSelected = false };
        var selection = TrackSelection.FromOptions([video], [audio], [subtitle], convertAudio: true, convertVideo: false)!;
        var request = ConversionWorkspace.PrepareTrackSelection("engine.ps1", "videos", "profile", false, ["A B.mkv"], selection);
        Check(selection.VideoPositions.SequenceEqual([0]) && selection.AudioPositions.SequenceEqual([2]) &&
            request.ArgumentList.Contains("-BridgeConvertAudio") && !request.ArgumentList.Contains("-BridgeConvertVideo") &&
            request.ArgumentList[^1] == "A B.mkv" &&
            TrackSelection.FromOptions([], [audio], [], convertAudio: false, convertVideo: false) is null,
            "Track job preparation keeps selected positions and rejects selections without video");

        var files = new[] { new AnalysisItem { FilePath = "A B.mkv" } };
        var profile = new BatchProfileSelection(true, false, false, true, false, false, false, true, false, true);
        var languageJob = ConversionWorkspace.PrepareLanguageProfile("engine.ps1", "videos", "profile", false, files, profile);
        var preview = ConversionWorkspace.PrepareConversion("engine.ps1", "videos", "profile", false, files, "DOVI_HDR10", "22", preview: true);
        Check(languageJob.ArgumentList.Contains("-BridgeKeepBestAudio") && languageJob.ArgumentList.Contains("-BridgeConvertAudio") &&
            languageJob.ArgumentList.Contains("spa") && languageJob.ArgumentList.Contains("eng") &&
            languageJob.ArgumentList[^1] == "A B.mkv" && preview.ArgumentList.Contains("-BridgePreviewConvert") &&
            preview.ArgumentList.Contains("-BridgeDolbyQuality") && preview.ArgumentList.Contains("22"),
            "Conversion and batch profiles prepare bridge flags outside the windows");
    }

    private static void StudioThemeWorkflow()
    {
        static Color Brush(string name) => ((SolidColorBrush)Application.Current.FindResource(name)).Color;
        Check(Brush("AppBackground") == Color.FromRgb(21, 23, 27) && Brush("Surface") == Color.FromRgb(28, 31, 36) &&
            Brush("SurfaceRaised") == Color.FromRgb(37, 41, 48) && Brush("Divider") == Color.FromRgb(50, 54, 62) &&
            Brush("Accent") == Color.FromRgb(139, 186, 255), "The application loads the studio color tokens");

        var icon = new Path { Style = (Style)Application.Current.FindResource("StudioIcon"),
            Data = (Geometry)Application.Current.FindResource("IconRestoration") };
        Check(icon.Width == 16 && icon.Height == 16 && icon.StrokeThickness == 1.5,
            "Studio icons use 16-pixel geometry and a consistent 1.5-pixel stroke");

        var uri = new Uri("/FixMyVid;component/src/FixMyVid.Desktop/FixMyVid.ico", UriKind.Relative);
        using var iconStream = Application.GetResourceStream(uri).Stream;
        var iconFrames = new IconBitmapDecoder(iconStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames;
        int[] sizes = [16, 24, 32, 48, 64, 128, 256];
        Check(iconFrames.All(frame => frame.PixelWidth == frame.PixelHeight) &&
            iconFrames.Select(frame => frame.PixelWidth).Order().SequenceEqual(sizes) &&
            Application.Current.FindResource("BrandMark") is DataTemplate &&
            Application.Current.FindResource("BrandMonochrome") is Geometry,
            "The Windows icon decodes at all seven sizes and both WPF mark variants load");
    }

    private static void StudioNavigationWorkflow(MainWindow main)
    {
        var navigation = (ListBox)main.FindName("WorkspaceNavigation");
        var action = (Button)main.FindName("ConvertButton");
        var inspector = (ColumnDefinition)main.FindName("InspectorColumn");
        var selectedFile = ((DataGrid)main.FindName("FilesGrid")).SelectedItem;

        var editor = (ContentControl)main.FindName("EditorHost");
        Check(navigation.Items.Count == 6 && editor.Content is DockPanel && inspector.Width.IsStar && inspector.MinWidth >= 400,
            "Library opens beside the conversion plan and its primary action");

        navigation.SelectedIndex = 1;
        Check(editor.Content is TextBlock &&
            ReferenceEquals(selectedFile, ((DataGrid)main.FindName("FilesGrid")).SelectedItem),
            "Restoration starts source setup inline and keeps the selected video");

        navigation.SelectedIndex = 4;
        Check(((FrameworkElement)main.FindName("QueueWorkspace")).Visibility == Visibility.Visible &&
            ((FrameworkElement)main.FindName("FileWorkspace")).Visibility == Visibility.Collapsed &&
            inspector.Width.Value == 0 && action.Visibility == Visibility.Collapsed,
            "The live queue shows job status with the file inspector out of view");

        navigation.SelectedIndex = 5;
        var activity = (TextBlock)main.FindName("ActivityText");
        activity.Text = "Working on 1 of 1: sample (20%)";
        activity.Text = "Working on 1 of 1: sample (40%)";
        var log = (ListBox)main.FindName("WorkspaceLogList");
        Check(((FrameworkElement)main.FindName("LogWorkspace")).Visibility == Visibility.Visible &&
            log.Items.Cast<WorkspaceLogEntry>().Count(entry => entry.Message.StartsWith("Working on")) == 1 &&
            ((WorkspaceLogEntry)log.Items[^1]).Message.EndsWith("(40%)"),
            "Logs keep the current file progress without retaining every progress tick");
        activity.Text = "Ready";
        navigation.SelectedIndex = 0;
        Check(action is { IsEnabled: true, Content: "Create copy" } &&
            ((FrameworkElement)main.FindName("FileWorkspace")).Visibility == Visibility.Visible,
            "Returning to the library restores Create copy and the current selection");
    }

    private static void ComparisonLayoutWorkflow()
    {
        Check(ComparisonLayout.Size(960, 540, 720, 600, false, 1, 1) == (720, 405) &&
            ComparisonLayout.Size(960, 540, 600, 400, true, 1.5, 1.5) == (640, 360) &&
            ComparisonLayout.Divider(720, .25) == 180 && ComparisonLayout.Divider(720, 2) == 720,
            "Comparison fits both panes and keeps one comparison pixel per screen pixel at 1:1");
        var source = new AnalysisItem { FilePath = @"C:\Videos\Series\Episode.mkv" };
        Check(StudioWorkspace.OutputFolder(WorkspaceArea.Restoration, [source], @"C:\Videos") == @"C:\Videos\Series" &&
            StudioWorkspace.OutputFolder(WorkspaceArea.Conversion, [source], @"C:\Videos") == @"C:\Videos\Series",
            "Conversion and restoration show the actual destination inside a subfolder");
    }
}
