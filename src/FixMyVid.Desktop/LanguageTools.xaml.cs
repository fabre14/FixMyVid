using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private async void Languages_Click(object sender, RoutedEventArgs e)
    {
        var files = GetActionSelection();
        var batch = ((Button)sender).Tag as string == "batch";
        if (_busy || HasInlineTool || _queue?.HasActive == true || (batch && files.Count == 0))
        { ActivityText.Text = "Wait for active jobs or mark files for Smart Batch."; return; }
        if (LocateLegacyFile("analizar_pelis_mejorado.ps1") is not string script) return;
        try
        {
            if (!batch) files = [FilesGrid.SelectedItem as AnalysisItem ?? files.FirstOrDefault() ?? new AnalysisItem()];
            var folder = _selectedFolder ?? Directory.GetCurrentDirectory();
            SetAnalysisBusy(true);
            var profile = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var recursive = IncludeSubfoldersCheck.IsChecked == true;
            var settings = await MediaBridge.RunAsync<SettingsBridgeResponse>(MediaBridge.CreateRequest(script, "-BridgeGetSettings", folder, profile, recursive));
            if (!StudioWorkspace.HasFfmpeg(settings)) throw new InvalidOperationException("Set FFmpeg and FFprobe in Settings.");
            var station = new LanguageTools(batch, files, settings, (item, type) => MediaBridge.RunAsync<ConversionResponse>(
                ConversionWorkspace.PrepareConversion(script, folder, profile, recursive, [item], type, "18")))
            { Owner = this };
            if (batch) station.ConfigureBatch(_queue, folder, profile, recursive, _preferences.ExportFolder);
            if (station.ShowDialog() == true && batch) NavigateTo(WorkspaceArea.Queue);
        }
        catch (Exception ex) { ActivityText.Text = ex.Message; }
        finally { SetAnalysisBusy(false); }
    }
}

public partial class LanguageTools : Window
{
    readonly List<AnalysisItem> files;
    readonly SettingsBridgeResponse tools;
    readonly Func<AnalysisItem, string, Task<ConversionResponse>> convert;
    readonly List<(AnalysisItem item, string type, long stamp)> jobs = [];
    readonly CancellationTokenSource stop = new();
    string SourceFile => video ?? files[0].FilePath;
    bool running;
    DirectoryInfo? scratch;
    void AcceptOcr(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Caption.Parse(Caption.Render(cues)).Count != cues.Count) throw new InvalidDataException("Review cue breaks.");
            dirty = false; DialogResult = true;
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }
    void Clean()
    {
        try { scratch?.Delete(true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        scratch = null;
    }
    internal LanguageTools(bool batch, List<AnalysisItem> sources, SettingsBridgeResponse settings, Func<AnalysisItem, string, Task<ConversionResponse>> run)
    {
        InitializeComponent();
        files = sources; tools = settings; convert = run;
        Title = Heading.Text = batch ? $"Smart Batch   /   {files.Count} {(files.Count == 1 ? "file" : "files")}" : $"Subtitle Station   /   {Path.GetFileName(SourceFile)}";
        Batch.Visibility = batch ? Visibility.Visible : Visibility.Collapsed;
        Studio.Visibility = batch ? Visibility.Collapsed : Visibility.Visible;
        Closed += (_, _) => { stillRequest++; stop.Cancel(); StopClip(); Clean(); };
        Closing += (_, e) => { if (!Discard()) e.Cancel = true; else dirty = false; };
        Closing += (_, e) => { if (!e.Cancel && running) { e.Cancel = true; Status.Text = "Stopping after the active operation…"; stop.Cancel(); } };
        void Reset() { QueueBatch.IsEnabled = RunBatch.IsEnabled = false; ClearReport(); jobs.Clear(); }
        foreach (var box in new[] { Audio, Subs }) box.TextChanged += (_, _) => Reset();
        SubKind.SelectionChanged += (_, _) => { Sdh.IsEnabled = SubKind.SelectedIndex == 0; Reset(); };
        foreach (var box in new[] { Ac, Hdr, Sdh, Srt, UseProfile }) box.Click += (_, _) => Reset();
        if (!batch) Loaded += async (_, _) =>
        {
            if (Approve.Visibility == Visibility.Visible) { StationActions.Visibility = ApplyButton.Visibility = Visibility.Collapsed; return; }
            await Work(() => SetSource(SourceFile));
        };
    }
    async Task Work(Func<Task> action)
    {
        if (running) return;
        running = true; Studio.IsEnabled = Batch.IsEnabled = false; Status.Text = "Working…";
        try { await action(); }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally { running = false; Studio.IsEnabled = Batch.IsEnabled = true; if (stop.IsCancellationRequested) Close(); }
    }
    async Task<string> Tool(string exe, params string[] args)
    {
        stop.Token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var p = Process.Start(info)!;
        using var reg = stop.Token.Register(() => { try { p.Kill(true); } catch { } });
        var output = p.StandardOutput.ReadToEndAsync();
        var err = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync(stop.Token);
        if (p.ExitCode != 0) throw new InvalidDataException(string.IsNullOrWhiteSpace(err) ? $"{Path.GetFileName(exe)} failed ({p.ExitCode}). Check runtime dependencies." : err.Length > 400 ? err[^400..] : err);
        return await output;
    }
    void ClearReport()
    {
        Report.Items.Clear(); Report.Visibility = Visibility.Collapsed; EmptyPlan.Visibility = Visibility.Visible;
        Status.Text = "Review the current rules to continue.";
    }
    internal void AddReport(string file, string state, string summary, string detail, string before = "", string after = "", string hint = "")
    {
        EmptyPlan.Visibility = Visibility.Collapsed; Report.Visibility = Visibility.Visible;
        Report.Items.Add(new
        {
            File = file,
            State = state,
            Summary = summary,
            Detail = detail,
            Before = before,
            After = after,
            Hint = hint,
            Tone = state is "SKIPPED" or "FAILED" ? System.Windows.Media.Brushes.SandyBrown : FindResource("Accent")
        });
    }
    async Task<LanguageTrack[]> Probe(string file) => LanguageTrack.Read(await Tool(tools.FfprobeDetected, "-v", "error", "-show_streams", "-of", "json", file));
    async void Review(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        Clean(); jobs.Clear(); ClearReport(); QueueBatch.IsEnabled = RunBatch.IsEnabled = false;
        foreach (var file in files)
        {
            stop.Token.ThrowIfCancellationRequested();
            Status.Text = "Reviewing " + file.RelativePath;
            try
            {
                long stamp = File.GetLastWriteTimeUtc(file.FilePath).Ticks;
                var tracks = await Probe(file.FilePath);
                var a = LanguageTrack.Pick(tracks.Where(t => t.Kind == "audio"), Audio.Text);
                if (a.Length == 0 && tracks.Any(t => t.Kind == "audio")) throw new InvalidDataException("Choose audio");
                var s = LanguageTrack.Pick(tracks.Where(t => t.Kind == "subtitle" && MatchesKind(t, SubKind.SelectedIndex, Sdh.IsChecked == true)), Subs.Text);
                if (SubKind.SelectedIndex > 0 && s.Length == 0 && Subs.Text.Trim() != "") throw new InvalidDataException("Requested subtitle type missing");
                bool srt = Srt.IsChecked == true && s.Length > 0;
                if (srt && s.Any(t => !t.Image && t.Codec is not ("ass" or "ssa" or "webvtt" or "subrip" or "text" or "mov_text"))) throw new InvalidDataException("Review image or unsupported track in Subtitle Station");
                bool auto = UseProfile.IsChecked == true;
                var recommendation = auto ? file.SelectedConversionType : "";
                bool hdr = Hdr.IsChecked == true && file.Hdr10;
                if (hdr && file.DolbyVision) throw new InvalidDataException("Review Dolby Vision separately");
                bool ac = Ac.IsChecked == true && a.Any(t => t.Codec is "dts" or "truehd");
                var video = tracks.Where(t => t.Kind == "video").Select(t => t.Index).ToArray();
                if (video.Length == 0 || hdr && video.Length != 1) throw new InvalidDataException("Review video streams");
                var reviewed = new Dictionary<int, string>();
                foreach (var sub in s.Where(t => srt && t.Image))
                {
                    var editor = new LanguageTools(false, [file], tools, convert) { Owner = this };
                    editor.Approve.Visibility = Visibility.Visible;
                    editor.Tracks.Visibility = editor.ReadButton.Visibility = editor.ImportButton.Visibility = Visibility.Collapsed;
                    editor.Display(await Recognize(sub, file.FilePath));
                    editor.Heading.Text = $"Review OCR · {file.RelativePath} · {sub}";
                    if (editor.ShowDialog() != true) throw new InvalidDataException("OCR not approved");
                    scratch ??= Directory.CreateTempSubdirectory("FixMyVid-reviewed-");
                    var path = Path.Combine(scratch.FullName, Guid.NewGuid() + ".srt");
                    await File.WriteAllTextAsync(path, Caption.Render(editor.cues), Encoding.UTF8);
                    reviewed[sub.Index] = path;
                }
                var action = ChooseAction(recommendation, hdr, file.Hdr10 || file.DolbyVision, a.Length > 0);
                var item = new AnalysisItem { FilePath = file.FilePath, PendingTracks = new(video, a.Select(t => t.Index).ToArray(), s.Select(t => t.Index).ToArray(), ac, false, srt, true, reviewed) };
                jobs.Add((item, action, stamp));
                var impact = CopyImpact.For(file, action, item.PendingTracks);
                string TracksKept(string type, LanguageTrack[] chosen)
                {
                    int total = tracks.Count(t => t.Kind == type);
                    return total == 0 ? "None" : $"{chosen.Length}/{total}  " + string.Join(" · ", chosen.Select(t => $"#{t.Index + 1} {t.Lang.ToUpperInvariant()} {t.Codec}"));
                }
                var picture = hdr ? "HDR10 → SDR" : action == "VIDEO" ? "Encode H.264" : impact.Summary;
                var detail = $"Audio   {TracksKept("audio", a)}\nSubtitles   {TracksKept("subtitle", s)}";
                AddReport(file.RelativePath, "READY", picture + (hdr || action == "VIDEO" ? (a.Length > 0 ? " · AC-3" : "") + (srt ? " · SRT" : "") : ""), detail, CopyImpact.Size(file.SourceBytes), impact.Estimate, impact.Note);
            }
            catch (Exception ex) { AddReport(file.RelativePath, "SKIPPED", ex.Message, "No output"); }
        }
        QueueBatch.IsEnabled = queue != null && jobs.Count > 0;
        RunBatch.IsEnabled = jobs.Count > 0;
        Status.Text = $"{jobs.Count} ready · {files.Count - jobs.Count} skipped. Only listed tracks will be retained.";
    });
    async void Execute(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        int count = 0; QueueBatch.IsEnabled = RunBatch.IsEnabled = false;
        foreach (var (item, type, stamp) in jobs)
        {
            stop.Token.ThrowIfCancellationRequested();
            Status.Text = "Processing " + Path.GetFileName(item.FilePath);
            try
            {
                if (File.GetLastWriteTimeUtc(item.FilePath).Ticks != stamp) throw new InvalidDataException("Source changed. Review again.");
                var result = await convert(item, type);
                count += result.Converted;
                AddReport(Path.GetFileName(item.FilePath), "SAVED", string.Join("\n", result.OutputPaths), "");
            }
            catch (Exception ex) { AddReport(Path.GetFileName(item.FilePath), "FAILED", ex.Message, ""); }
            Report.ScrollIntoView(Report.Items[Report.Items.Count - 1]);
        }
        Status.Text = $"{count} copies created from {jobs.Count} jobs. Originals unchanged.";
    });
    List<Caption> cues = [];
    void NextWarning(object sender, RoutedEventArgs e)
    {
        var next = cues.Skip(List.SelectedIndex + 1).Concat(cues.Take(List.SelectedIndex + 1)).FirstOrDefault(c => c.Uncertain);
        if (next == null) { Status.Text = "No low-confidence cues marked. Review the text and timings before export."; return; }
        List.SelectedItem = next;
        List.ScrollIntoView(next);
    }
}
