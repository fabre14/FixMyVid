using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FixMyVid.Next;

internal static partial class Program
{
    static string root = "", work = "", script = "", ffmpeg = "", ffprobe = "";
    static int checks;
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && args[0].StartsWith('-') && Environment.GetEnvironmentVariable(HdrTestFfmpeg) is { } proxy)
                return HdrEncoderTestChild(proxy, args);
            root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
            work = Path.Combine(root, "tests", "artifacts", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            script = Path.Combine(root, "FixMyVid.Legacy", "analizar_pelis_mejorado.ps1");
            if(args.Contains("--verify-update"))
            {
                var update=DesktopUpdate.Check(CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine($"Installed {AppInfo.Version}, stable {update.Version}, newer {update.IsNewer(AppInfo.Version)}");
                var setup=update.Download(new Progress<int>(),CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine($"Verified {update.Size} bytes {update.Digest}");
                DesktopUpdate.Discard(setup);
                return 0;
            }
            var benchmark = args.Skip(1).Contains("--benchmark");
            var repeatNvenc = args.Skip(1).Contains("--repeat-nvenc");
            if (args.Skip(1).Contains("--ui-only"))
            {
                Ui();
                Console.WriteLine($"PASS: {checks} UI checks. Artifacts: {work}");
                return 0;
            }
            if (!benchmark && !repeatNvenc) Ui(args.Contains("--benchmark-library"));
            using var settings = MediaBridge.RunAsync<JsonDocument>(Request(script, "-BridgeGetSettings")).GetAwaiter().GetResult();
            ffmpeg = settings.RootElement.GetProperty("FfmpegDetected").GetString()!;
            ffprobe = settings.RootElement.GetProperty("FfprobeDetected").GetString()!;
            Check(File.Exists(ffmpeg) && File.Exists(ffprobe), "Configured FFmpeg and FFprobe are available");
            if (args.Contains("--check-fixes"))
            {
                WebExportWorkflow().GetAwaiter().GetResult();
                LibraryHealthWorkflow().GetAwaiter().GetResult();
                CropWorkflow().GetAwaiter().GetResult();
                QuickWorkflow();
                Integration().GetAwaiter().GetResult();
                Console.WriteLine($"PASS: {checks} checks. Artifacts: {work}");
                return 0;
            }
            if (args.Contains("--benchmark-library"))
            {
                var sample = Path.Combine(work, "source.mkv");
                Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "color=s=160x90:d=1", "-c:v", "libx264", sample).GetAwaiter().GetResult();
                LibraryCacheWorkflow(Path.Combine(work, "library"), sample, 30).GetAwaiter().GetResult();
                return 0;
            }
            if (repeatNvenc)
            {
                var engine = new RestorationEngine(ffmpeg, ffprobe);
                for (var iteration = 1; iteration <= 20; iteration++)
                {
                    VerifyHdrFallbackAsync(Path.Combine(work, $"nvenc-{iteration:D2}"), engine, isolated: true).GetAwaiter().GetResult();
                    Console.WriteLine($"PASS: simulated HDR10 NVENC fallback {iteration}/20");
                }
                return 0;

            }
            if (benchmark)
            {
                if (args.Contains("--esrgan")) EsrganBenchmarkAsync(args.Contains("--streaming-only"), args.Contains("--memory-stress")).GetAwaiter().GetResult();
                else RestorationBenchmarkAsync(args.Contains("--cugan") ? RestorationMode.Cugan : RestorationMode.Span).GetAwaiter().GetResult();
                return 0;
            }
            if (args.Contains("--studio-only"))
            {
                QuickWorkflow();
                Console.WriteLine($"PASS: {checks} studio checks. Artifacts: {work}");
                return 0;
            }
            LibraryHealthWorkflow().GetAwaiter().GetResult();
            SceneAndHardwareWorkflow().GetAwaiter().GetResult();
            WebExportWorkflow().GetAwaiter().GetResult();
            QuickWorkflow();
            QueueWorkflow().GetAwaiter().GetResult();
            AutomationWorkflow().GetAwaiter().GetResult();
            RestorationVideoWorkflow().GetAwaiter().GetResult();
            PreCleanupWorkflow().GetAwaiter().GetResult();
            CropWorkflow().GetAwaiter().GetResult();
            LoudnessWorkflow().GetAwaiter().GetResult();
            RestorationRegressionWorkflow().GetAwaiter().GetResult();
            GpuEncodingWorkflow().GetAwaiter().GetResult();
            DnnRestorationWorkflow().GetAwaiter().GetResult();
            NativeRestorationWorkflow().GetAwaiter().GetResult();
            RestorationCutWorkflow().GetAwaiter().GetResult();
            CuganStreamingWorkflow().GetAwaiter().GetResult();
            EsrganStreamingWorkflow().GetAwaiter().GetResult();
            Integration().GetAwaiter().GetResult();
            RestorationWorkflow().GetAwaiter().GetResult();
            Console.WriteLine($"PASS: {checks} checks. Artifacts: {work}");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        checks++; Console.WriteLine("PASS: " + name);
    }
    static void Ui(bool measureLibrary = false)
    {
        // The smoke harness creates its own windows and uses isolated queue fixtures.
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var theme in new[] { "Tokens", "Controls", "Icons" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"/FixMyVid;component/src/FixMyVid.Desktop/Themes/{theme}.xaml", UriKind.Relative)
            });
        var release=new DesktopUpdate("1.5.0","","",3,"");
        Check(release.IsNewer("1.5.0-preview.1") && !release.IsNewer("1.5.0") && !release.IsNewer("1.10.0"),"Update order handles previews and prevents downgrades");
        try{release.Verify(new MemoryStream([1,2,3]),CancellationToken.None).GetAwaiter().GetResult();throw new Exception("Corrupt update accepted");}
        catch(InvalidDataException){Check(true,"Reject installer hash mismatch");}
        var sample = Path.Combine(Directory.CreateTempSubdirectory("fmv-test-").FullName, "setup.exe");
        File.WriteAllBytes(sample, [1,2,3]);
        try { release.VerifyPublisher(sample, new string('A',64), CancellationToken.None).GetAwaiter().GetResult(); throw new Exception("Unsigned installer accepted"); }
        catch (InvalidDataException) { Check(true,"Reject unsigned installer in signed update mode"); }
        finally { DesktopUpdate.Discard(sample); }
        Check(!Directory.Exists(Path.GetDirectoryName(sample)), "Canceled installer directory removed");
        var forced=new LanguageTrack("subtitle",0,"eng","ass","",false,true);
        Check(LanguageTools.MatchesKind(forced,2,false)&&!LanguageTools.MatchesKind(forced,1,false)&&!LanguageTools.MatchesKind(forced,3,false),"Filter forced subtitles");
        Check(LanguageTools.ChooseAction("AUDIO_SUBS",false,false,true)=="AUDIO" && LanguageTools.ChooseAction("VIDEO",true,true,true)=="HDR10_SDR","TV rules keep explicit track and HDR choices");
        var captions = Caption.Parse("1\n00:00:01,000 --> 00:00:02,000\n¡Qué tal!\n\n2\n00:00:05,000 --> 00:00:06,000\nGoodbye");
        Caption.Adjust(captions,-100,200);
        Check(Caption.Parse(Caption.Render(captions))[1].Start == 5100 && captions[0].Start == 900, "SRT round trip with offset and drift");
        var languages = LanguageTrack.Read("""{"streams":[{"codec_type":"subtitle","tags":{"language":"spa","title":"SDH"}},{"codec_type":"subtitle","tags":{"language":"eng"},"disposition":{"forced":1}}]}""");
        Check(LanguageTrack.Pick(languages,"eng").Single().Forced && languages[0].Sdh && LanguageTrack.Pick(languages.Reverse(),"spa,eng")[0].Lang=="spa", "Language priorities and accessibility flags");
        var studio = new LanguageTools(false,[new AnalysisItem { FilePath = Environment.GetEnvironmentVariable("FMV_TEST_PGS") ?? "test.mkv" }],new SettingsBridgeResponse { FfmpegDetected = "ffmpeg" },(_,_)=>throw new NotSupportedException());
        if (Environment.GetEnvironmentVariable("FMV_TEST_PGS") != null)
        {
            var task = studio.Recognize(new LanguageTrack("subtitle",0,"eng","hdmv_pgs_subtitle","",false,false));
            while(!task.IsCompleted) System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.Background);
            var cue = task.GetAwaiter().GetResult().Single();
            Check(cue.Start==1000 && cue.End==3000 && cue.Text.Contains("Hello World"), "PGS OCR and boundaries");
        }
        studio.Close();
        if (Environment.GetEnvironmentVariable("FMV_STATION_VIDEO") is string stationVideo)
        {
            var station = new LanguageTools(false,[new AnalysisItem { FilePath=stationVideo }],new SettingsBridgeResponse { FfmpegDetected="ffmpeg", FfprobeDetected="ffprobe" },(_,_)=>throw new NotSupportedException());
            var oldContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            try
            {
                async Task ExerciseStation()
                {
                    station.WindowStartupLocation=WindowStartupLocation.Manual;
                    station.Left=-5000;
                    station.ShowInTaskbar=false;
                    station.ShowActivated=false;
                    station.Player.Volume=0;
                    station.Show();
                    for(int i=0;i<100 && station.Tracks.Items.Count==0;i++)await Task.Delay(50);
                    Check(station.Tracks.Items.Count==2,"Station loads both embedded tracks");
                    var cue = new Caption(1000,2500,"Spanish · ¡Hola!");
                    station.Display([cue],new LanguageTrack("subtitle",0,"spa","subrip","Spanish",false,false));
                    var clip = await station.MakeClip(cue);
                    Check((await Run("ffprobe","-v","error","-show_entries","stream=codec_name",clip)).Contains("aac"),"Station preview has AAC audio");
                    for(int i=0;i<50 && station.Frame.Source==null;i++)await Task.Delay(50);
                    Check(station.Frame.Source!=null,"Station displays the selected scene");
                    CaptureStudio(station,"Station",1080,728);
                    station.SceneButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    for(int i=0;i<100 && station.Player.Position.TotalMilliseconds<120;i++)await Task.Delay(50);
                    Check(station.Player.Position.TotalMilliseconds>=120 && station.SceneSeek.IsEnabled,"Station plays local clip and enables seeking");
                    station.LaterButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    var nudged=cue.Start;
                    station.UndoButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    station.Display([cue],new LanguageTrack("subtitle",0,"spa","subrip","Spanish",false,false));
                    Check(nudged==1100 && cue.Start==1000, "Station nudges and undoes a cue");
                    var output=Path.Combine(work,"station.mkv");
                    await station.Mux(output);
                    Check((await Run("ffmpeg","-v","error","-i",output,"-map","0:s:0","-f","srt","-")).Contains("¡Hola!"),"Station replaces one track");
                    Check((await Run("ffmpeg","-v","error","-i",output,"-map","0:s:1","-f","srt","-")).Contains("Unchanged"),"Station preserves other tracks");
                    station.Display([cue,new Caption(3200,4100,"Second example")]);
                    station.Search.Text="EXAMPLE";
                    station.FindButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    Check(station.List.SelectedIndex==1,"Station finds an edited phrase");
                    await station.Mux(Path.Combine(work,"added.mkv"));
                    File.Delete(output);
                    File.Delete(Path.Combine(work,"added.mkv"));
                }
                var task=ExerciseStation();
                while(!task.IsCompleted)System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.Background);
                task.GetAwaiter().GetResult();
            }
            finally{SynchronizationContext.SetSynchronizationContext(oldContext);station.Close();}
        }
        var smart = new LanguageTools(true,[new AnalysisItem { FilePath="episode.mkv" }],new SettingsBridgeResponse(),(_,_)=>throw new NotSupportedException());
        Check(smart.Batch.Visibility==Visibility.Visible && !smart.RunBatch.IsEnabled,"Smart Batch requires review");
        smart.RuleFile=Path.Combine(work,"smart-presets.json");
        smart.ConfigureBatch(null,work,"test",false,null);
        smart.RuleName.Text="Original audio";smart.Audio.Text="eng, spa";smart.SubKind.SelectedIndex=2;
        smart.RuleSave.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        smart.Audio.Text="*";smart.SubKind.SelectedIndex=0;
        smart.RuleLoad.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(smart.Audio.Text=="eng, spa" && smart.SubKind.SelectedIndex==2 && !smart.RunBatch.IsEnabled,"Preset restores language priority and requires fresh review");
        var samplePlan=new AnalysisItem{SourceBytes=1073741824,DurationSeconds=600,AudioCodecs="DTS",StreamFacts=[new("audio","dts","eng",1536000)]};
        Check(CopyImpact.For(samplePlan,"AUDIO").Estimate=="≈ "+CopyImpact.Size(1073741824-67200000),"Audio estimate replaces original bitrate");
        Check(CopyImpact.For(samplePlan,"VIDEO").Estimate=="Variable","Variable-quality encode does not promise a size");
        Check(CopyImpact.For(samplePlan,"REMUX_CONTAINER").Estimate=="≈ 1 GiB","Remux estimate preserves source size");
        samplePlan.StreamFacts=[new("audio","dts","eng",0)];
        Check(CopyImpact.For(samplePlan,"AUDIO").Estimate=="Unknown","Missing bitrate disables estimate");
        smart.AddReport("Episode 01.mkv","READY","Copy video · Convert to SRT","Audio   2/3   #2 ENG · #1 SPA\nSubtitles   1/5   #4 ENG","2 GiB","≈ 1.8 GiB");
        smart.AddReport("Episode 02.mkv","SKIPPED","Missing eng","No output");
        CaptureStudio(smart,"SmartBatch",880,680);
        smart.Audio.Text="spa";
        Check(smart.Report.Items.Count==0 && !smart.RunBatch.IsEnabled,"Changed rules clear reviewed files");
        smart.Close();
        if (measureLibrary) BenchmarkFilter();
        WorkspaceStateWorkflow();
        LibrarySelectionWorkflow();
        SegmentSelectionWorkflow();
        WebExportEditorWorkflow();
        StudioThemeWorkflow();
        ComparisonLayoutWorkflow();
        var restoration = RestorationGuideWorkflow();
        var conversion = new ConversionEditor();
        conversion.UpdateScope(ConversionScope.FromFiles([new AnalysisItem { Hdr10 = true, VideoCodec = "hevc", SubtitleCodecs = "subrip" }]));
        var combo = (System.Windows.Controls.ComboBox)conversion.FindName("ActionCombo");
        Check(conversion.ConversionType == "RECOMMENDED" &&
            combo.Items.Cast<System.Windows.Controls.ComboBoxItem>().Any(item => Equals(item.Tag, "HDR10_SDR_HEVC") && item.Visibility == Visibility.Visible),
            "HDR10 keeps the recommended action selected and offers explicit HEVC tone mapping");
        Check(combo.Items.Cast<System.Windows.Controls.ComboBoxItem>().Where(i => i.Tag.ToString() is "VIDEO" or "VIDEO_NO_SUBS").All(i => i.Visibility == Visibility.Collapsed),
            "HDR selection offers tone mapping instead of incompatible plain encodes");
        var settings = new SettingsWindow(new SettingsInfo("ffmpeg", "ffprobe", "", "", true, true, 3));
        Check(settings.SizeToContent == SizeToContent.Height && settings.Icon is not null &&
            ((System.Windows.Controls.ComboBox)settings.FindName("DefaultDispatch")).SelectedIndex == 1 &&
            ((System.Windows.Controls.ComboBox)settings.FindName("ParallelJobs")).SelectedIndex == 2 &&
            settings.FindName("OpenSubtitlesKeyBox") is null && settings.FindName("TmdbKeyBox") is null,
            "Settings sizes to content and loads queue preferences without obsolete credential fields");
        FrameworkElement[] views =
        [
            new MainWindow(), restoration, new ComparisonWindow(Path.Combine(work, "comparison.mp4")), new BatchProfilePanel(),
            conversion, new TracksPanel([new(0, "H.264 · 1080p")], [new(0, "Spanish / AC3 / 5.1")], [new(0, "Spanish / SRT")]),
            new SubtitlesPanel(), new AboutWindow(), new ManualRenameWindow("Test series"), new ConversionPreviewPanel([]),
            new OpenSubtitlesResultsPanel([]), new RenamePreviewWindow([]), new TvmazeShowPickerWindow([]), settings,
            new SubtitleExtractPanel([new(0, "Spanish / SRT")])
        ];
        foreach (var view in views)
        {
            if (view is MainWindow or ComparisonWindow)
                Check(((Window)view).Icon is not null, $"{view.GetType().Name} uses the bundled Windows icon");
            if (view is MainWindow main)
            {
                CaptureStudio(main, "Welcome");
                var list = main.Library.Items;
                list.Add(JsonSerializer.Deserialize<AnalysisItem>("""{"RelativePath":"Arrival (2016).mkv","VideoCodec":"hevc","Resolution":"3840x2160","AudioCodecs":"truehd, ac3","SubtitleCodecs":"subrip","Status":"AUDIO","SelectedConversionType":"AUDIO","Action":"Convert audio to AC3; copy the video unchanged."}""")!);
                list.Add(JsonSerializer.Deserialize<AnalysisItem>("""{"RelativePath":"Planet Earth S01E02.mkv","VideoCodec":"h264","Resolution":"1920x1080","AudioCodecs":"aac","SubtitleCodecs":"subrip","Status":"OK"}""")!);
                void Invoke(string method, params object[] values) => typeof(MainWindow).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(main, values);
                Invoke("UpdateDashboard"); Invoke("ApplyFilter");
                var grid = (System.Windows.Controls.DataGrid)main.FindName("FilesGrid"); grid.SelectedIndex = 0;
                var dock = (System.Windows.Controls.DockPanel)((System.Windows.Controls.ContentControl)main.FindName("EditorHost")).Content;
                var editor = (ConversionEditor)dock.Children[0];
                var summary = (System.Windows.Controls.TextBlock)main.FindName("PlanTitle");
                ((System.Windows.Controls.ComboBox)main.FindName("DispatchMode")).SelectedIndex = 0;
                var fix = (System.Windows.Controls.Button)main.FindName("ConvertButton");
                Check(fix.IsEnabled && (string)fix.Content == "Create copy", "A focused row enables its recommended action without a batch checkbox");
                Invoke("SetAnalysisBusy", true);
                Check(!((System.Windows.Controls.Button)main.FindName("ChooseFolderButton")).IsEnabled && !grid.IsEnabled &&
                    !((System.Windows.Controls.TextBox)main.FindName("SearchText")).IsEnabled &&
                    !((System.Windows.Controls.ListBox)main.FindName("WorkspaceNavigation")).IsEnabled,
                    "Active jobs lock folder, filters, navigation and selection changes");
                Invoke("SetAnalysisBusy", false);
                var search = (System.Windows.Controls.TextBox)main.FindName("SearchText"); search.Text = "Arrival";
                Check(grid.Items.Count == 1, "Filename search filters the library"); search.Text = "";
                var hdr = JsonSerializer.Deserialize<AnalysisItem>("""{"RelativePath":"HDR10 compatible but dim.mkv","VideoCodec":"hevc","Resolution":"3840x2160","Hdr10":true,"Status":"OK","SelectedConversionType":"NONE"}""")!;
                list.Add(hdr); Invoke("ApplyFilter"); grid.SelectedItem = hdr;
                Check(!fix.IsEnabled, "Compatible HDR10 waits for an explicit action in Advanced conversion");
                Invoke("SetAnalysisBusy", true); Check(!fix.IsEnabled, "HDR fix remains locked during active work"); Invoke("SetAnalysisBusy", false);
                var targets = ConversionWorkspace.GetTargets(list.Cast<AnalysisItem>().ToList(), "HDR10_SDR_HEVC");
                Check(targets.Count == 1 && ReferenceEquals(targets[0], hdr), "Mixed selection targets only the HDR files stated in the dialog");
                var dv = JsonSerializer.Deserialize<AnalysisItem>("""{"RelativePath":"Yellowjackets S03E04.mkv","DolbyVision":true,"VideoCodec":"hevc","Resolution":"3840x2160","Container":"mkv","AudioCodecs":"eac3","SubtitleCodecs":"subrip","Status":"REVISAR","SelectedConversionType":"AUDIO","Reasons":["Dolby Vision detected. Convert to HDR10 if playback fails or colors look purple."]}""")!;
                list.Add(dv);
                Invoke("UpdateDashboard"); Invoke("ApplyFilter"); grid.SelectedItem = dv;
                Check(fix.IsEnabled && summary.Text.Contains("Dolby Vision to HDR10", StringComparison.Ordinal), "Focused Dolby Vision explains its recommended HDR10 action");
                Invoke("SelectVisible_Click", main, new RoutedEventArgs());
                Check(summary.Text.Contains("2 of 4 videos") && ((System.Windows.Controls.TextBlock)main.FindName("PlanReason")).Text.Contains("2 excluded"), "Mixed batches show how many videos have a recommended fix");
                Invoke("ClearSelection_Click", main, new RoutedEventArgs());
                grid.SelectedItem = dv;
                var dvTargets = ConversionWorkspace.GetTargets(list.Cast<AnalysisItem>().ToList(), "DOVI_HDR10");
                Check(dvTargets.Count == 1 && ReferenceEquals(dvTargets[0], dv), "Dolby Vision conversion targets only Dolby Vision files in a mixed selection");
                StudioNavigationWorkflow(main);
            }
            var content = view is Window window ? (FrameworkElement)window.Content : view;
            var width = double.IsFinite(view.Width) ? (int)view.Width - 40 : 720;
            var height = double.IsFinite(view.Height) ? (int)view.Height - 70 : 540;
            if (view is Window shell && content is System.Windows.Controls.Panel panel) panel.Background = shell.Background;
            content.Measure(new Size(width, height));
            content.Arrange(new Rect(0, 0, width, height)); content.UpdateLayout();
            view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            content.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(work, view.GetType().Name + ".png")); encoder.Save(stream);
            Check(true, view.GetType().Name + " construction and layout");
            (view as Window)?.Close();
        }
    }
    private static System.Windows.Controls.Image? FindStill(DependencyObject node)
    {
        if (node is System.Windows.Controls.Image image && image.Name == "Still") return image;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (FindStill(VisualTreeHelper.GetChild(node, i)) is { } result) return result;
        return null;
    }

    private static void CaptureStudio(Window main, string section, int width = 1004, int height = 701)
    {
        var root = (FrameworkElement)main.Content;
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
        main.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(work, $"Studio-{section}.png"));
        encoder.Save(stream);
    }

    static void QuickWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "quick-workflow")).FullName;
        var source = Path.Combine(folder, "Example.avi");
        Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=160x90:r=12:d=1", "-c:v", "mpeg4", source).GetAwaiter().GetResult();
        var previousContext = SynchronizationContext.Current;
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
        var main = new MainWindow();
        try
        {
            void WaitUntil(Func<bool> done)
            {
                var elapsed = Stopwatch.StartNew();
                var frame = new System.Windows.Threading.DispatcherFrame();
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
                timer.Tick += (_, _) => frame.Continue = !done() && elapsed.Elapsed < TimeSpan.FromSeconds(30);
                timer.Start();
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                timer.Stop();
                Check(done(), "Desktop operation completes without a confirmation dialog");
            }

            var open = typeof(MainWindow).GetMethod("OpenFolderAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var emptyFolder = Directory.CreateDirectory(Path.Combine(work, "empty-library")).FullName;
            var emptyScan = (Task)open.Invoke(main, new object[] { emptyFolder })!;
            WaitUntil(() => emptyScan.IsCompleted);
            emptyScan.GetAwaiter().GetResult();
            Check(((FrameworkElement)main.FindName("FileFilters")).Visibility == Visibility.Visible &&
                ((FrameworkElement)main.FindName("StartActions")).Visibility == Visibility.Visible,
                "Empty folders keep subfolder controls and both open actions available");
            var analysis = (Task)open.Invoke(main, new object[] { folder })!;
            WaitUntil(() => analysis.IsCompleted);
            analysis.GetAwaiter().GetResult();
            var grid = (System.Windows.Controls.DataGrid)main.FindName("FilesGrid");
            Check(grid.Items.Count == 1 && grid.SelectedItem is not null, "Opening a folder immediately shows and selects its video");
            var picture = (System.Windows.Controls.TextBlock)main.FindName("DetailsPicture");
            Check(picture.Text.Contains("12 FPS", StringComparison.Ordinal) && picture.Text.Contains("yuv420p", StringComparison.Ordinal),
                "The source inspector shows frame rate and pixel format from the scan");
            ((System.Windows.Controls.ComboBox)main.FindName("DispatchMode")).SelectedIndex = 0;
            var navigation = (System.Windows.Controls.ListBox)main.FindName("WorkspaceNavigation");
            main.Stills.Configure(ffmpeg);
            Check(grid.SelectedItem is AnalysisItem {SourceBytes: >0, StreamFacts.Length: >0},"Library analysis exposes stream facts and byte size");
            CaptureStudio(main, "Library");
            var item = grid.SelectedItem as AnalysisItem ?? throw new Exception("No selected source");
            var frame = main.Stills.GetAsync(item, CancellationToken.None);
            WaitUntil(() => frame.IsCompleted);
            var repeat = main.Stills.GetAsync(item, CancellationToken.None);
            Check(frame.Result is { IsFrozen: true } && repeat.IsCompletedSuccessfully && ReferenceEquals(frame.Result, repeat.Result),
                "A library thumbnail decodes in memory and is reused for this source");
            var row = (System.Windows.Controls.DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(0);
            var image = FindStill(row) ?? throw new Exception("Missing library thumbnail");
            image.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            Check(image.Source != null, "A realized video row displays its source thumbnail");
            CaptureStudio(main, "Library");
            var toggle = (System.Windows.Controls.MenuItem)main.FindName("PreviewStills");
            toggle.IsChecked = false;
            toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            ((FrameworkElement)main.Content).UpdateLayout();
            Check(image.Source == null && image.FindResource("ThumbnailVisibility") is Visibility.Collapsed,
                "Turning thumbnails off hides the frame and releases its image");
            image.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            var reason = (System.Windows.Controls.TextBlock)main.FindName("PlanReason");
            Check(!reason.Text.Contains("AC-3") && ((System.Windows.Controls.TextBlock)main.FindName("PlanAudio")).Text == "None",
                "The output plan makes no audio promise on a silent video");
            var editorHost = (System.Windows.Controls.ContentControl)main.FindName("EditorHost");
            navigation.SelectedIndex = 1;
            WaitUntil(() => editorHost.Content is RestorationEditor);
            var restoration = (RestorationEditor)editorHost.Content;
            ((System.Windows.Controls.ComboBox)restoration.FindName("GoalCombo")).SelectedIndex = 1;
            CompactEditorWorkflow(main, restoration);
            var restoreStatus = (System.Windows.Controls.TextBlock)restoration.FindName("StatusText");
            Check(restoration.CanRun, $"Inline Lanczos validates the selected source ({restoreStatus.Text})");
            Check(((System.Windows.Controls.Button)main.FindName("ConvertButton")).IsEnabled,
                "The shared Run action is enabled for valid restoration settings");
            Check(Application.Current.Windows.Cast<Window>().All(window => window == main || !window.IsVisible),
                "Restoration prepares the selected source inside the studio without opening a window");
            navigation.SelectedIndex = 0;
            var conversion = (ConversionEditor)((System.Windows.Controls.DockPanel)editorHost.Content).Children[0];
            var action = (System.Windows.Controls.ComboBox)conversion.FindName("ActionCombo");
            Check(action.Items.Cast<System.Windows.Controls.ComboBoxItem>()
                .Where(option => option.Tag is "AUDIO" or "AUDIO_SUBS" or "SUBS" or "VIDEO_NO_SUBS" or "NORMALIZE_R128")
                .All(option => option.Visibility == Visibility.Collapsed), "A silent video without subtitles only offers applicable actions");
            // Programmatic selection must remain safe even if a hidden option is restored.
            action.SelectedItem = action.Items.Cast<System.Windows.Controls.ComboBoxItem>().Single(item => Equals(item.Tag, "NORMALIZE_R128"));
            WaitUntil(() => ((System.Windows.Controls.ContentControl)((System.Windows.Controls.DockPanel)editorHost.Content).Children[1]).Content is RestorationEditor);
            Check(((System.Windows.Controls.Button)main.FindName("ConvertButton")).IsEnabled == false,
                "Inline loudness setup keeps Run unavailable when the source has no audio");
            action.SelectedIndex = 0;
            ((System.Windows.Controls.ComboBox)main.FindName("DispatchMode")).SelectedIndex = 0;
            var preview = (System.Windows.Controls.Button)conversion.FindName("PreviewButton");
            preview.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            var toolHost = (System.Windows.Controls.ContentControl)main.FindName("InlineToolHost");
            WaitUntil(() => toolHost.Content is ConversionPreviewPanel);
            var plan = (ConversionPreviewPanel)toolHost.Content;
            Check(((System.Windows.Controls.TextBox)plan.FindName("CommandsText")).Text.Contains("Example_fixed.mkv", StringComparison.Ordinal) &&
                !File.Exists(Path.Combine(folder, "Example_fixed.mkv")), "Command preview opens in the studio without executing the conversion");
            ((System.Windows.Controls.Button)plan.FindName("BackButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitUntil(() => toolHost.Content is null);
            var convert = (System.Windows.Controls.Button)main.FindName("ConvertButton");
            Check(convert.IsEnabled, "An inline action can be run on the focused video");
            convert.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitUntil(() => convert.IsEnabled);
            Check(File.Exists(Path.Combine(folder, "Example_fixed.mkv")) && File.Exists(source), "Convert creates a playable copy beside the original in one click");
            var openOutput = (System.Windows.Controls.Button)main.FindName("OpenOutputFolderButton");
            Check(openOutput.Visibility == Visibility.Visible && Equals(openOutput.ToolTip, Path.Combine(folder, "Example_fixed.mkv")),
                "Show output targets the published file");
            var probe = Run(ffprobe, "-v", "error", "-show_entries", "stream=codec_name", Path.Combine(folder, "Example_fixed.mkv"));
            WaitUntil(() => probe.IsCompleted);
            Check(probe.GetAwaiter().GetResult().Contains("codec_name=h264", StringComparison.Ordinal), "FFprobe reads the video produced by the desktop workflow");
            navigation.SelectedIndex = 1;
            Check(openOutput.Visibility == Visibility.Collapsed, "Changing tools clears the previous output shortcut");
            Check(ReferenceEquals(editorHost.Content, restoration) && convert.IsEnabled,
                "Returning to the same source preserves restoration settings");
            ((System.Windows.Controls.ComboBox)restoration.FindName("SizeCombo")).SelectedIndex = 0;
            ((System.Windows.Controls.ComboBox)restoration.FindName("EncoderCombo")).SelectedIndex = 1;
            convert.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitUntil(() => convert.IsEnabled);
            var result = (System.Windows.Controls.TextBlock)main.FindName("ActivityText");
            Check(result.Text.StartsWith("Saved beside the original: ", StringComparison.Ordinal) &&
                Directory.GetFiles(folder, "*.mkv").Length == 2,
                "The shared Run button completes a real Lanczos restoration");
            navigation.SelectedIndex = 2;
            WaitUntil(() => editorHost.Content is SegmentEditor { HasDuration: true });
            var split = (SegmentEditor)editorHost.Content;
            ((System.Windows.Controls.ComboBox)split.FindName("CutEncoding")).SelectedIndex = 1;
            ((System.Windows.Controls.TextBox)split.FindName("OutTime")).Text = "00:00:00.500";
            split.Strip.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            WaitUntil(()=>editorHost.Content is SegmentEditor splitEditor && splitEditor.Strip.HasThumbnails);
            CaptureStudio(main, "Split");
            Check(convert.IsEnabled, "The dedicated Split view uses the shared Run action");
            convert.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitUntil(() => convert.IsEnabled);
            Check(File.Exists(Path.Combine(folder, "Example_corte_01.mkv")), "The studio exports a manual cut from Split");
            navigation.SelectedIndex = 3;
            WaitUntil(() => editorHost.Content is WebExportEditor { HasSource: true });
            ((WebExportEditor)editorHost.Content).Strip.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            WaitUntil(()=>editorHost.Content is WebExportEditor web && web.Strip.HasThumbnails);
            CaptureStudio(main, "Web");
            navigation.SelectedIndex = 4;
            CaptureStudio(main, "Queue");
            navigation.SelectedIndex = 5;
            CaptureStudio(main, "Activity");
            navigation.SelectedIndex = 0;
            var nested = Directory.CreateDirectory(Path.Combine(folder, "nested")).FullName;
            var copied = Path.Combine(nested, "Example.mp4");
            var twin = Path.Combine(nested, "Example.avi");
            File.Copy(source, copied);
            File.Copy(source, twin);
            var drop = main.OpenDropAsync([copied, source, copied]);
            WaitUntil(() => drop.IsCompleted);
            drop.GetAwaiter().GetResult();
            Check(grid.Items.Count == 2 && grid.Items.Cast<AnalysisItem>().Select(item => item.FilePath).ToHashSet().SetEquals([source, copied]),
                "Dropping several files ignores siblings and duplicate paths across subfolders");
            var single = main.OpenDropAsync([twin]);
            WaitUntil(() => single.IsCompleted);
            single.GetAwaiter().GetResult();
            Check(grid.Items.Count == 1 && grid.SelectedItem is AnalysisItem dropped && dropped.FilePath == twin,
                "Dropping one video selects only that file");
            var active = (AnalysisItem)grid.SelectedItem!;
            WaitUntil(() => active.Health != null);
            Check(active.Health is { Deep: false, Severity: HealthSeverity.OK }, "A focused video receives a quick check automatically");
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            foreach (var mode in new[] { "SelectedQuick", "SelectedDeep" })
            {
                active.Health = null;
                typeof(MainWindow).GetMethod("CheckHealth_Click", flags)!.Invoke(main,
                    [new System.Windows.Controls.MenuItem { Tag = mode }, new RoutedEventArgs()]);
                WaitUntil(() => grid.IsEnabled);
                Check(active.Health is { Severity: HealthSeverity.OK } && active.Health.Deep == mode.EndsWith("Deep") &&
                    ((System.Windows.Controls.Expander)main.FindName("DetailsContent")).IsExpanded && picture.Text.Contains("12 FPS"),
                    $"The {mode} scan opens the source details without losing metadata");
            }
            typeof(MainWindow).GetMethod("Tracks_Click", flags)!.Invoke(main, [main, new RoutedEventArgs()]);
            WaitUntil(() => toolHost.Content is TracksPanel);
            var tracksPanel = (TracksPanel)toolHost.Content;
            typeof(TracksPanel).GetMethod("Apply_Click", flags)!.Invoke(tracksPanel, [tracksPanel, new RoutedEventArgs()]);
            WaitUntil(() => active.PendingTracks != null);
            Check(!Directory.EnumerateFiles(nested, "*_fixed*").Any() && convert.IsEnabled,
                "Saving tracks creates no file and leaves the fix available");
            var rescan = (Task)typeof(MainWindow).GetMethod("AnalyzeFolderAsync", flags)!.Invoke(main, [true])!;
            WaitUntil(() => rescan.IsCompleted);
            rescan.GetAwaiter().GetResult();
            Check(grid.SelectedItem is AnalysisItem { PendingTracks: not null }, "A profile refresh preserves edits on unchanged media");
            var pair = new[] { new AnalysisItem { FilePath = copied }, new AnalysisItem { FilePath = twin } };
            var planned = MediaBridge.RunAsync<ConversionPreviewResponse>(ConversionWorkspace.PrepareConversion(script,
                folder, "samsung_tizen_qled", true, pair, "REMUX_CONTAINER", "18", preview: true));
            WaitUntil(() => planned.IsCompleted);
            var paths = planned.GetAwaiter().GetResult().Plans!.Select(plan => plan.OutputPath).ToArray();
            var converted = MediaBridge.RunAsync<ConversionResponse>(ConversionWorkspace.PrepareConversion(script,
                folder, "samsung_tizen_qled", true, pair, "REMUX_CONTAINER", "18"));
            WaitUntil(() => converted.IsCompleted);
            Check(paths.Distinct().Count() == 2 && paths.All(File.Exists) && paths.All(path => Path.GetDirectoryName(path) == nested) &&
                converted.GetAwaiter().GetResult().OutputPaths.SequenceEqual(paths) &&
                File.ReadAllBytes(twin).SequenceEqual(File.ReadAllBytes(source)) && File.ReadAllBytes(copied).SequenceEqual(File.ReadAllBytes(source)),
                "Same-stem batch preview matches distinct published copies and preserves both originals");


        }
        finally
        {
            main.Close();
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    static async Task RestorationWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "restoration")).FullName;
        var source = Path.Combine(folder, "Ejemplo película.avi");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=720x304:r=24:d=2.5",
            "-f", "lavfi", "-i", "anoisesrc=a=0.1:d=2.5", "-c:v", "mpeg4", "-c:a", "libmp3lame", source);
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var media = await engine.InspectAsync(source, CancellationToken.None);
        Check(RestorationEngine.GetDimensions(media, 1080) == (1920, 810), "Upscaling fits widescreen content without stretching");
        var original = await File.ReadAllBytesAsync(source);
        foreach (var mode in Enum.GetValues<RestorationMode>())
        {
            if (RestorationTools.NeedsComponent(mode) && RestorationTools.Find(mode) is null)
            {
                Console.WriteLine($"SKIP: optional component for {mode} is not installed");
                continue;
            }
            foreach (double? sample in new double?[] { 0.3, null })
            {
                var elapsed = Stopwatch.StartNew();
                var output = await engine.RestoreAsync(new(source, mode, 1080, 0, sample),
                    media, new Progress<RestorationProgress>(), CancellationToken.None);
                var seconds = elapsed.Elapsed.TotalSeconds;
                var restored = await engine.InspectAsync(output, CancellationToken.None);
                Check(mode switch
                {
                    RestorationMode.AudioAi or RestorationMode.RnNoise => restored.Audio.Count == 2 && restored.Width == (sample.HasValue ? 0 : 720),
                    RestorationMode.Rife => restored.Width == 720 && restored.Height == 304 && restored.Fps == "48/1" &&
                        restored.Audio.Count == (sample.HasValue ? 0 : 1),
                    RestorationMode.Clean => restored.Width == 720 && restored.Height == 304 && restored.Audio.Count == (sample.HasValue ? 0 : 1),
                    _ => restored.Width == 1920 && restored.Height == 810 && restored.Audio.Count == (sample.HasValue ? 0 : 1)
                }, $"{mode} produces a valid {(sample.HasValue ? "sample" : "full output")} in {seconds:F2} s");
                if (mode == RestorationMode.Rife && !sample.HasValue)
                {
                    var count = await Run(ffprobe, "-v", "error", "-count_frames", "-select_streams", "v:0",
                        "-show_entries", "stream=nb_read_frames", "-of", "csv=p=0", output);
                    var normalized = await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0:V:0", "-vf", $"fps={media.Fps}:start_time=0", "-f", "framehash", "-");
                    var expected = normalized.Split('\n').Count(line => line.Length > 0 && !line.StartsWith('#')) * 2;
                    Check(int.Parse(count.Trim()) == expected, "RIFE preserves the normalized frames and their interpolated midpoints across batch boundaries");
                }
            }
        }
        Check(original.SequenceEqual(await File.ReadAllBytesAsync(source)), "Restoration preserves the original AVI");
    }

    static async Task NativeRestorationWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "native-restoration")).FullName;
        var source = Path.Combine(folder, "Example.avi");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x180:r=24:d=2.5",
            "-f", "lavfi", "-i", "anoisesrc=a=0.1:d=2.5", "-c:v", "mpeg4", "-c:a", "libmp3lame", source);
        var engine = new RestorationEngine(ffmpeg, ffprobe);
        var media = await engine.InspectAsync(source, CancellationToken.None);
        foreach (var mode in new[] { RestorationMode.Fsrcnnx, RestorationMode.Anime4K, RestorationMode.RnNoise })
        {
            if (RestorationTools.Find(mode) is null) continue;
            var sample = await engine.RestoreAsync(new(source, mode, 720, 0, 0.25), media,
                new Progress<RestorationProgress>(), CancellationToken.None);
            var result = await engine.InspectAsync(sample, CancellationToken.None);
            Check(RestorationTools.IsAudio(mode) ? result.Audio.Count == 2 : result.Width == 1280 && result.Height == 720,
                $"Native {mode} produces a valid sample from a nonzero timestamp");
        }
        if (RestorationTools.Find(RestorationMode.Rife) is null && RestorationTools.FindRifeStream() is null) return;
        foreach (var (mode, start) in new (RestorationMode, double?)[] { (RestorationMode.Lanczos, null), (RestorationMode.Fsrcnnx, 0.25), (RestorationMode.Span, null), (RestorationMode.Dnn, null) })
        {
            if (RestorationTools.NeedsComponent(mode) && RestorationTools.Find(mode) is null) continue;
            var streamed = false;
            var output = await engine.RestoreAsync(new(source, mode, 720, 0, start, DoubleFps: true),
                media, new InlineProgress(value => { if (value.Backend == "RIFE · streaming") streamed = true; }), CancellationToken.None);
            var result = await engine.InspectAsync(output, CancellationToken.None);
            Check(result.Width == 1280 && result.Height == 720 && result.Fps == "48/1" && result.Audio.Count == (start.HasValue ? 0 : 1),
                $"RIFE and {mode} produce one {$"{(start.HasValue ? "sample" : "full output")}"} at 1280 × 720 and 48 FPS");
            if (mode == RestorationMode.Lanczos)
            {
                var count = await Run(ffprobe, "-v", "error", "-count_frames", "-select_streams", "v:0",
                    "-show_entries", "stream=nb_read_frames", "-of", "csv=p=0", output);
                var normalized = await Run(ffmpeg, "-v", "error", "-i", source, "-map", "0:V:0", "-vf",
                    $"fps={media.Fps}:start_time=0", "-f", "framehash", "-");
                var expected = normalized.Split('\n').Count(line => line.Length > 0 && !line.StartsWith('#')) * 2;
                Check(int.Parse(count.Trim()) == expected, "The RIFE pipe transfers every normalized frame across batch boundaries");
                if (RestorationTools.FindRifeStream() is not null)
                    Check(streamed, "Combined restoration uses the bundled native RIFE streaming process");
            }
        }
        using var cancel = new CancellationTokenSource();
        try
        {
            await engine.RestoreAsync(new(source, RestorationMode.Lanczos, 720, 0, null, DoubleFps: true),
                media, new InlineProgress(value => { if (value.Status == "Interpolating frames with RIFE…") cancel.Cancel(); }), cancel.Token);
            throw new Exception("FAIL: cancelling a combined restore did not stop the pipe");
        }
        catch (OperationCanceledException)
        {
            Check(!Directory.EnumerateFiles(folder, ".fixmyvid-restoration-*").Any(), "Cancelling a combined restore closes the pipe and cleans the partial output");
        }
    }

    static async Task RestorationCutWorkflow()
    {
        if (RestorationTools.Find(RestorationMode.Rife) is not null)
        {
            var folder = Directory.CreateDirectory(Path.Combine(work, "restoration-cut")).FullName;
            var engine = new RestorationEngine(ffmpeg, ffprobe);
            var cut = Path.Combine(folder, "hard-cut.mkv");
            await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i",
                "color=black:s=128x72:r=2:d=1[dark];color=white:s=128x72:r=2:d=1[light];[dark][light]concat",
                "-r", "2", "-c:v", "libx264", cut);
            var cutMedia = await engine.InspectAsync(cut, CancellationToken.None);
            var timing = new RestorationMetrics();
            var restored = await engine.RestoreAsync(new(cut, RestorationMode.Rife, 1080, 0, null),
                cutMedia, new Progress<RestorationProgress>(), CancellationToken.None, timing);
            var luma = Path.Combine(folder, "luma.raw");
            await Run(ffmpeg, "-v", "error", "-i", restored, "-vf", "crop=2:2,format=gray", "-f", "rawvideo", luma);
            var pixels = await File.ReadAllBytesAsync(luma);
            Check(pixels.Length == 32 && pixels[12] < 10 && pixels[16] > 240,
                "RIFE holds the pre-cut frame for the midpoint and starts the next shot at the original timestamp");
            Check(timing is { PreparedFps: 2, OutputFps: 4, OutputFrames: 8, RifeInterpolated: 2, RifeCutRepeats: 1, RifeEndRepeats: 1 },
                "RIFE timing counts interpolated frames, hard-cut holds and the final duplicate separately");
            if (RestorationTools.FindUpscaleStream() is null || RestorationTools.FindRifeStream() is null ||
                RestorationTools.Find(RestorationMode.Span) is null) return;
            var withAudio = Path.Combine(folder, "cut-with-audio.mkv");
            await Run(ffmpeg, "-v", "error", "-i", cut, "-f", "lavfi", "-i",
                "sine=frequency=1000:sample_rate=48000:duration=2", "-map", "0:v", "-map", "1:a", "-c", "copy", withAudio);
            var spanMedia = await engine.InspectAsync(withAudio, CancellationToken.None);
            foreach (var combine in new[] { false, true })
            {
                var native = false;
                var profile = new RestorationMetrics(profile: true);
                var output = await engine.RestoreAsync(new(withAudio, RestorationMode.Span, 720, 0, null, DoubleFps: combine),
                    spanMedia, new InlineProgress(value => native |= value.Backend == "SPAN · streaming"), CancellationToken.None, profile);
                var actual = await engine.InspectAsync(output, CancellationToken.None);
                Check(native && profile.PeakBatchBytes == 0 && profile.PngEncodeCpu == TimeSpan.Zero &&
                    actual.Width == 1280 && actual.Height == 720 && actual.Aspect == 16d / 9 && profile.OutputFrames == (combine ? 8 : 4),
                    $"SPAN streaming (RIFE={combine}) preserves frame count and aspect without PNG batches");
                var center = Path.Combine(folder, $"span-luma-{combine}.raw");
                await Run(ffmpeg, "-v", "error", "-i", output, "-vf", "crop=2:2,format=gray", "-f", "rawvideo", center);
                var values = await File.ReadAllBytesAsync(center);
                var boundary = combine ? 16 : 8;
                Check(values.Length == boundary * 2 && values[boundary - 4] < 30 && values[boundary] > 220,
                    "SPAN retains the original hard cut and RIFE holds");
                var audio = await Run(ffmpeg, "-v", "error", "-i", output, "-map", "0:a", "-f", "framehash", "-");
                var originalAudio = await Run(ffmpeg, "-v", "error", "-i", withAudio, "-map", "0:a", "-f", "framehash", "-");
                Check(actual.Audio.Count == 1 && Math.Abs(actual.Duration - 2) <= 0.001 && audio == originalAudio,
                    "SPAN preserves decoded audio samples and their timestamps");
            }
        }
    }

    static ProcessStartInfo Request(string target, params string[] arguments)
    {
        var info = new ProcessStartInfo(); info.ArgumentList.Add("-File"); info.ArgumentList.Add(target);
        foreach (var value in arguments) info.ArgumentList.Add(value);
        return info;
    }
    static async Task<JsonDocument> Bridge(params string[] arguments)
    {
        var all = new List<string>(arguments) { "-Carpeta", work, "-FfmpegPath", ffmpeg, "-FfprobePath", ffprobe };
        return await MediaBridge.RunAsync<JsonDocument>(Request(script, all.ToArray()));
    }
    static async Task<string> Run(string exe, params string[] args)
    {
        var info = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException(await error);
        return await output;
    }
    static async Task Integration()
    {
        var echo = Path.Combine(work, "echo.ps1");
        await File.WriteAllTextAsync(echo, "param([string[]]$Files,[int[]]$Positions,[bool]$Validate,[switch]$Enabled) @{Files=$Files; Positions=$Positions; Validate=$Validate; Enabled=[bool]$Enabled} | ConvertTo-Json -Compress");
        using var typed = await MediaBridge.RunAsync<JsonDocument>(Request(echo, "-Files", "película [1].mkv", "O'Brien $file; test.mkv", "-Positions", "0", "2", "-Validate", "false", "-Enabled"));
        Check(typed.RootElement.GetProperty("Files")[0].GetString() == "película [1].mkv" && typed.RootElement.GetProperty("Files").GetArrayLength() == 2, "Unicode and multiple filenames survive transport");
        Check(typed.RootElement.GetProperty("Positions")[1].GetInt32() == 2 && !typed.RootElement.GetProperty("Validate").GetBoolean() && typed.RootElement.GetProperty("Enabled").GetBoolean(), "Integer arrays, false booleans and switches retain their types");
        var srt = Path.Combine(work, "sample.srt");
        await File.WriteAllTextAsync(srt, "1\n00:00:00,000 --> 00:00:01,800\nPrueba de subtítulos.\n");
        var first = Path.Combine(work, "Prueba S01E01 [á].mkv"); var second = Path.Combine(work, "Prueba S01E02.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "color=c=navy:s=160x90:r=12:d=2", "-f", "lavfi", "-i", "sine=frequency=440:duration=2", "-i", srt, "-map", "0:v", "-map", "1:a", "-map", "1:a", "-map", "2:s", "-c:v", "libx264", "-c:a", "aac", "-c:s", "srt", "-metadata:s:a:0", "language=spa", "-metadata:s:a:1", "language=eng", "-metadata:s:s:0", "language=spa", first);
        File.Copy(first, second);
        var original = await File.ReadAllBytesAsync(first);
        using var analysis = await Bridge("-BridgeAnalyze", "-NoSubfolders");
        Check(analysis.RootElement.GetProperty("Items").GetArrayLength() == 2, "Real two-file library analysis");
        Check(!analysis.RootElement.TryGetProperty("Probes", out _), "Default bridge responses omit raw probe data");
        await LibraryCacheWorkflow(Path.Combine(work, "metadata-cache"), first, 2);
        using var tracks = await Bridge("-BridgeInspectTracks", "-BridgeFilePath", first);
        Check(tracks.RootElement.GetProperty("Items").GetArrayLength() == 4, "Video, two audio tracks and subtitle inspected");
        using var preview = await Bridge("-BridgePreviewConvert", "-BridgeConversionType", "REMUX_CONTAINER", "-BridgeFilePath", first, second);
        Check(preview.RootElement.GetProperty("Plans").GetArrayLength() == 2, "Batch conversion preview");
        using var conversion = await Bridge("-BridgeConvert", "-BridgeConversionType", "REMUX_CONTAINER", "-BridgeFilePath", first, second);
        Check(conversion.RootElement.GetProperty("Converted").GetInt32() == 2, "Real batch remux creates two copies");
        var progressPath = Path.Combine(work, "progress.json");
        using (var lockedProgress = new FileStream(progressPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        using (var lockedConversion = await Bridge("-BridgeConvert", "-BridgeConversionType", "REMUX_CONTAINER", "-BridgeProgressPath", progressPath, "-BridgeFilePath", second))
        {
            Check(lockedConversion.RootElement.GetProperty("Converted").GetInt32() == 1, "An exclusively locked progress file cannot abort a conversion");
        }
        using var trackedConversion = await Bridge("-BridgeConvert", "-BridgeConversionType", "REMUX_CONTAINER", "-BridgeProgressPath", progressPath, "-BridgeFilePath", second);
        using var progress = JsonDocument.Parse(await File.ReadAllTextAsync(progressPath));
        Check(trackedConversion.RootElement.GetProperty("Converted").GetInt32() == 1 && progress.RootElement.GetProperty("FilePercent").GetInt32() == 100,
            "Published conversion reports 100 percent through the shared progress file");
        using var selection = await Bridge("-BridgeApplyTracks", "-BridgeVideoPosition", "0", "-BridgeAudioPosition", "0", "1", "-BridgeFilePath", first, second);
        Check(selection.RootElement.GetProperty("Converted").GetInt32() == 2, "Multiple exact audio tracks and no subtitles across batch");
        var reverse = Path.Combine(work,"reverse.mkv");
        await Run(ffmpeg,"-v","error","-i",first,"-map","0:v","-map","0:a:1","-map","0:a:0","-map","0:s","-c","copy",reverse);
        foreach(var source in new[]{first,reverse})
        {
            var languageStreams = LanguageTrack.Read(await Run(ffprobe,"-v","error","-show_streams","-of","json",source));
            var english = LanguageTrack.Pick(languageStreams.Where(t=>t.Kind=="audio"),"eng").Single();
            var job = new AnalysisItem { FilePath=source, PendingTracks=new([0],[english.Index],[0],false,false,true,true) };
            var copy = await MediaBridge.RunAsync<ConversionResponse>(ConversionWorkspace.PrepareConversion(script,work,"samsung_tizen_qled",false,[job],"REMUX_CONTAINER","18"));
            var outputTracks = LanguageTrack.Read(await Run(ffprobe,"-v","error","-show_streams","-of","json",copy.OutputPaths.Single()));
            Check(outputTracks.Single(t=>t.Kind=="audio").Lang=="eng" && outputTracks.Single(t=>t.Kind=="subtitle").Codec=="subrip","Smart Batch keeps English regardless of position");
            File.Delete(copy.OutputPaths.Single());
        }
        File.Delete(reverse);
        if(Environment.GetEnvironmentVariable("FMV_TEST_PGS") is string fixture)
        {
            var imageFile = Path.Combine(work,"image.mkv");
            File.Copy(fixture,imageFile);
            var approved = Path.Combine(work,"reviewed.srt");
            await File.WriteAllTextAsync(approved,"1\n00:00:01,000 --> 00:00:03,000\nHello World\n");
            var recipe=new QueueRecipe(JobKind.Conversion,imageFile,work,"samsung_tizen_qled",false,Conversion:"REMUX_CONTAINER",Tracks:new([0],[],[0],false,false,true,true),ReviewedText:new(){[0]=await File.ReadAllTextAsync(approved)});
            var queuedImage=await QueuedMediaJobs.RunAsync(script,JsonSerializer.Deserialize<QueueRecipe>(JsonSerializer.Serialize(recipe))!,new Progress<RestorationProgress>(),CancellationToken.None);
            Check((await Run(ffmpeg,"-v","error","-i",queuedImage,"-map","0:s","-f","srt","-")).Contains("Hello World"),"Queued Smart Batch restores reviewed OCR after serialization");
            File.Delete(queuedImage);
            var job = new AnalysisItem { FilePath=imageFile, PendingTracks=new([0],[],[0],false,false,true,true,new(){[0]=approved}) };
            var copy = await MediaBridge.RunAsync<ConversionResponse>(ConversionWorkspace.PrepareConversion(script,work,"samsung_tizen_qled",false,[job],"REMUX_CONTAINER","18"));
            Check((await Run(ffmpeg,"-v","error","-i",copy.OutputPaths.Single(),"-map","0:s","-f","srt","-")).Contains("Hello World"),"Approved OCR replaces PGS");
            File.Delete(copy.OutputPaths.Single());
            File.Delete(imageFile);
        }
        var staged = new AnalysisItem { FilePath = first, PendingTracks = new TrackSelection([0], [1], [], false, false) };
        var combined = ConversionWorkspace.PrepareConversion(script, work, "samsung_tizen_qled", false, [staged], "AUDIO", "18");
        using var combinedResult = await MediaBridge.RunAsync<JsonDocument>(combined);
        var combinedFile = combinedResult.RootElement.GetProperty("OutputPaths").EnumerateArray().Single().GetString()!;
        using var combinedInfo = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-show_streams", "-of", "json", combinedFile));
        var streamsKept = combinedInfo.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        Check(streamsKept.Length == 2 && streamsKept[1].GetProperty("codec_name").GetString() == "ac3" &&
            streamsKept[1].GetProperty("tags").GetProperty("language").GetString() == "eng",
            "A single fix converts only the second audio track and removes subtitles");
        var recipePath = Path.Combine(work, "queued-track-plan.json");
        WorkflowJson.Write(recipePath, new QueueRecipe(JobKind.Conversion, first, work, "samsung_tizen_qled", false,
            Conversion: "RECOMMENDED", Tracks: staged.PendingTracks));
        var queuedFile = await QueuedMediaJobs.RunAsync(script, WorkflowJson.Read<QueueRecipe>(recipePath),
            new Progress<RestorationProgress>(), CancellationToken.None);
        using var queuedInfo = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-show_streams", "-of", "json", queuedFile));
        var queuedStreams = queuedInfo.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        Check(queuedStreams.Length == 2 && queuedStreams[1].GetProperty("tags").GetProperty("language").GetString() == "eng",
            "A persisted recommended queue job retains the exact track plan");
        var assFile = Path.Combine(work, "text-track.mkv");
        await Run(ffmpeg, "-v", "error", "-i", first, "-map", "0:v", "-map", "0:a:0", "-map", "0:s", "-map", "0:s",
            "-c", "copy", "-c:s", "ass", "-metadata:s:s:1", "language=eng", assFile);
        var srtCopy = await QueuedMediaJobs.RunAsync(script, new QueueRecipe(JobKind.Conversion, assFile, work, "samsung_tizen_qled", false,
            Conversion: "RECOMMENDED", Tracks: new TrackSelection([0], [0], [1], false, false, true), Extras: new(true, false)),
            new Progress<RestorationProgress>(), CancellationToken.None);
        using var srtInfo = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-show_streams", "-of", "json", srtCopy));
        var retained = srtInfo.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        Check(retained.Length == 3 && retained[2].GetProperty("codec_name").GetString() == "subrip" &&
            retained[2].GetProperty("tags").GetProperty("language").GetString() == "eng" &&
            retained[1].GetProperty("codec_name").GetString() == "ac3", "Normalize audio and keep only the chosen ASS as embedded SRT");
        var text = await Run(ffmpeg, "-v", "error", "-i", srtCopy, "-map", "0:s", "-f", "srt", "-");
        Check(text.Contains("Prueba de subtítulos."), "Spanish Unicode survives subtitle conversion");
        using var languages = await Bridge("-BridgeApplyLanguageProfile", "-BridgeAudioLanguage", "spa", "eng", "-BridgeRemoveAllSubtitles", "-BridgeFilePath", first, second);
        Check(languages.RootElement.GetProperty("Converted").GetInt32() == 2, "Spanish and English language batch");
        using var embed = await Bridge("-BridgeEmbedSrt", "-BridgeSrtPath", srt, "-BridgeFilePath", first);
        Check(embed.RootElement.GetProperty("Completed").GetInt32() == 1, "SRT embedding");
        using var extract = await Bridge("-BridgeExtractSubtitles", "-BridgeSubtitlePosition", "0", "-BridgeFilePath", first, second);
        Check(extract.RootElement.GetProperty("Completed").GetInt32() == 2, "Batch subtitle extraction");
        using var audio = await Bridge("-BridgeConvert", "-BridgeConversionType", "AUDIO", "-BridgeFilePath", first);
        Check(audio.RootElement.GetProperty("Converted").GetInt32() == 1, "Real AC3 audio conversion");
        using var video = await Bridge("-BridgeConvert", "-BridgeConversionType", "VIDEO", "-BridgeFilePath", first);
        Check(video.RootElement.GetProperty("Converted").GetInt32() == 1, "Real H.264 video conversion");
        var invalidSrt = Path.Combine(work, "invalid.srt"); await File.WriteAllTextAsync(invalidSrt, "invalid subtitles");
        try { using var ignored = await Bridge("-BridgeEmbedSrt", "-BridgeSrtPath", invalidSrt, "-BridgeFilePath", first); throw new Exception("Invalid subtitles were accepted"); }
        catch (InvalidOperationException) { Check(!Directory.GetFiles(work).Any(x => x.Contains(".fixmyvid-part-")), "Failed subtitle job cleans partial files"); }
        var cancel = Path.Combine(work, "cancel.signal"); await File.WriteAllTextAsync(cancel, "cancel");
        try { using var ignored = await Bridge("-BridgeConvert", "-BridgeConversionType", "REMUX_CONTAINER", "-BridgeCancelSignalPath", cancel, "-BridgeFilePath", first); throw new Exception("Cancellation was ignored"); }
        catch (InvalidOperationException ex) { Check(ex.Message.Contains("cancel", StringComparison.OrdinalIgnoreCase), "Cancellation returns controlled error"); }
        var longVideo = Path.Combine(work, "cancel-input.mkv");
        await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=1280x720:r=30:d=8", "-c:v", "libx264", "-preset", "ultrafast", longVideo);
        using var activeCancel = new CancellationTokenSource();
        var request = Request(script, "-BridgeConvert", "-Carpeta", work, "-FfmpegPath", ffmpeg, "-FfprobePath", ffprobe,
            "-BridgeConversionType", "VIDEO", "-BridgeFilePath", longVideo);
        var activeJob = new MediaTask().RunAsync<ConversionResponse>(request, _ => { }, activeCancel.Token);
        var started = Stopwatch.StartNew();
        while (!activeJob.IsCompleted && started.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (Directory.GetFiles(work).Any(x => x.Contains(".fixmyvid-part-"))) { activeCancel.Cancel(); break; }
            await Task.Delay(10);
        }
        try { await activeJob; throw new Exception("Active cancellation was not observed"); }
        catch (OperationCanceledException) when (activeCancel.IsCancellationRequested)
        {
            Check(!Directory.GetFiles(work).Any(x => x.Contains(".fixmyvid-part-")), "Cancellation during encoding removes partial output");
            Check(!File.Exists(request.ArgumentList[^1]) && !File.Exists(request.ArgumentList[^3]), "The shared runner removes progress and cancellation files");
        }
        await File.WriteAllTextAsync(Path.Combine(work, "broken.mkv"), "not media");
        using var broken = await Bridge("-BridgeAnalyze");
        Check(broken.RootElement.GetProperty("Items").EnumerateArray().Any(x => x.GetProperty("Status").GetString() == "ERROR"), "Corrupt media is an error row, not a crash");
        Check(original.SequenceEqual(await File.ReadAllBytesAsync(first)), "Original media remains byte-for-byte intact");
        using var exactProbe = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-show_streams", "-of", "json", selection.RootElement.GetProperty("OutputPaths")[0].GetString()!));
        var exactStreams = exactProbe.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        Check(exactStreams.Count(x => x.GetProperty("codec_type").GetString() == "audio") == 2 && exactStreams.All(x => x.GetProperty("codec_type").GetString() != "subtitle"), "Exact stream selection matches the resulting media");
        foreach (var output in Directory.GetFiles(work, "*_fixed*.mkv"))
        {
            using var probe = JsonDocument.Parse(await Run(ffprobe, "-v", "error", "-show_streams", "-of", "json", output));
            Check(probe.RootElement.GetProperty("streams").GetArrayLength() > 0, "Readable output: " + Path.GetFileName(output));
        }
        await HdrIntegration(first);
    }
}
