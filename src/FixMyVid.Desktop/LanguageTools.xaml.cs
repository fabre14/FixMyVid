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
        if (_busy || HasInlineTool || _queue?.HasActive == true || files.Count == 0 || (!batch && files.Count != 1))
        { ActivityText.Text = "Wait for active jobs and select one video for Subtitle Studio or mark files for Smart Batch."; return; }
        if (LocateLegacyFile("analizar_pelis_mejorado.ps1") is not string script || _selectedFolder is not string folder) return;
        try
        {
            SetAnalysisBusy(true);
            var profile = ProfileCombo.SelectedValue as string ?? "samsung_tizen_qled";
            var recursive = IncludeSubfoldersCheck.IsChecked == true;
            var settings = await MediaBridge.RunAsync<SettingsBridgeResponse>(MediaBridge.CreateRequest(script, "-BridgeGetSettings", folder, profile, recursive));
            if (!StudioWorkspace.HasFfmpeg(settings)) throw new InvalidOperationException("Set FFmpeg and FFprobe in Settings.");
            new LanguageTools(batch, files, settings, (item, type) => MediaBridge.RunAsync<ConversionResponse>(
                ConversionWorkspace.PrepareConversion(script, folder, profile, recursive, [item], type, "18")))
            { Owner = this }.ShowDialog();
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
    string SourceFile => files[0].FilePath;
    bool running;
    DirectoryInfo? scratch;
    void AcceptOcr(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Caption.Parse(Caption.Render(cues)).Count != cues.Count) throw new InvalidDataException("Review cue breaks.");
            DialogResult = true;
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
        Title = Heading.Text = batch ? $"Smart Batch   /   {files.Count} files" : $"Subtitle Studio   /   {Path.GetFileName(SourceFile)}";
        Batch.Visibility = batch ? Visibility.Visible : Visibility.Collapsed;
        Studio.Visibility = batch ? Visibility.Collapsed : Visibility.Visible;
        Closed += (_, _) => Clean();
        Closing += (_, e) => { if (running) { e.Cancel = true; Status.Text = "Stopping after the active operation…"; stop.Cancel(); } };
        void Reset() { RunBatch.IsEnabled = false; Report.Clear(); jobs.Clear(); }
        foreach (var box in new[] { Audio, Subs }) box.TextChanged += (_, _) => Reset();
        foreach (var box in new[] { Ac, Hdr, Sdh, Srt }) box.Click += (_, _) => Reset();
        if (!batch) Loaded += async (_, _) =>
        {
            if (Approve.Visibility == Visibility.Visible) return; await Work(async () =>
            {
                Tracks.ItemsSource = (await Probe(SourceFile)).Where(t => t.Kind == "subtitle").ToArray();
                Tracks.SelectedIndex = 0;
                Status.Text = "Load a track or import a UTF-8 SRT. Left is the extracted text, right is editable. Export before closing.";
            });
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
        if (p.ExitCode != 0) throw new InvalidDataException(err.Length > 400 ? err[^400..] : err);
        return await output;
    }
    async Task<LanguageTrack[]> Probe(string file) => LanguageTrack.Read(await Tool(tools.FfprobeDetected, "-v", "error", "-show_streams", "-of", "json", file));
    async void Review(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        Clean(); jobs.Clear(); Report.Clear(); RunBatch.IsEnabled = false;
        foreach (var file in files)
        {
            stop.Token.ThrowIfCancellationRequested();
            Report.AppendText(file.RelativePath + "  ·  ");
            try
            {
                long stamp = File.GetLastWriteTimeUtc(file.FilePath).Ticks;
                var tracks = await Probe(file.FilePath);
                var a = LanguageTrack.Pick(tracks.Where(t => t.Kind == "audio"), Audio.Text);
                if (a.Length == 0 && tracks.Any(t => t.Kind == "audio")) throw new InvalidDataException("Choose audio");
                var s = LanguageTrack.Pick(tracks.Where(t => t.Kind == "subtitle" && !(Sdh.IsChecked == true && t.Sdh)), Subs.Text);
                bool srt = Srt.IsChecked == true && s.Length > 0;
                if (srt && s.Any(t => !t.Image && t.Codec is not ("ass" or "ssa" or "webvtt" or "subrip" or "text" or "mov_text"))) throw new InvalidDataException("Review image or unsupported track in Subtitle Studio");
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
                var item = new AnalysisItem { FilePath = file.FilePath, PendingTracks = new(video, a.Select(t => t.Index).ToArray(), s.Select(t => t.Index).ToArray(), ac, false, srt, true, reviewed) };
                jobs.Add((item, hdr ? "HDR10_SDR" : "REMUX_CONTAINER", stamp));
                Report.AppendText($"{(hdr ? "SDR" : "Copy video")} · Audio {(hdr ? "all to AC-3" : ac ? "DTS / TrueHD to AC-3" : "copy")} [{string.Join(", ", a.AsEnumerable())}] · Subs {(srt ? "SRT" : "copy")} [{string.Join(", ", s.AsEnumerable())}]\n\n");
            }
            catch (Exception ex) { Report.AppendText($"SKIP · {ex.Message}\n\n"); }
        }
        RunBatch.IsEnabled = jobs.Count > 0;
        Status.Text = $"{jobs.Count} ready · {files.Count - jobs.Count} skipped. Only listed tracks will be retained.";
    });
    async void Execute(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        int count = 0; RunBatch.IsEnabled = false;
        foreach (var (item, type, stamp) in jobs)
        {
            stop.Token.ThrowIfCancellationRequested();
            Status.Text = "Processing " + Path.GetFileName(item.FilePath);
            try
            {
                if (File.GetLastWriteTimeUtc(item.FilePath).Ticks != stamp) throw new InvalidDataException("Source changed. Review again.");
                var result = await convert(item, type);
                count += result.Converted;
                Report.AppendText(string.Join("\n", result.OutputPaths) + "\n");
            }
            catch (Exception ex) { Report.AppendText($"Failed · {item.FilePath} · {ex.Message}\n"); }
            Report.ScrollToEnd();
        }
        Status.Text = $"{count} copies created from {jobs.Count} jobs. Originals unchanged.";
    });
    List<Caption> cues = [];
    void Display(List<Caption> result)
    {
        cues = result; List.ItemsSource = cues; List.SelectedIndex = 0;
        Status.Text = $"{cues.Count} cues · Estimated language {Caption.Guess(Caption.Render(cues))} · Edit on the right, export before closing.";
    }
    async void LoadTrack(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        if (Tracks.SelectedItem is not LanguageTrack t) throw new InvalidOperationException("Choose a track.");
        Display(t.Image ? await Recognize(t) : Caption.Parse(await Tool(tools.FfmpegDetected, "-v", "error", "-nostdin", "-i", SourceFile, "-map", $"0:s:{t.Index}", "-f", "srt", "pipe:1")));
    });
    async void Import(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "SubRip|*.srt" };
        if (dialog.ShowDialog(this) == true) await Work(async () => Display(Caption.Parse(await File.ReadAllTextAsync(dialog.FileName, new UTF8Encoding(false, true)))));
    }
    async void Export(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "SubRip|*.srt", FileName = Path.GetFileNameWithoutExtension(SourceFile) + ".edited.srt" };
        if (dialog.ShowDialog(this) == true) await Work(async () =>
        {
            if (!dialog.FileName.EndsWith(".srt", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use an .srt filename.");
            var text = Caption.Render(cues);
            if (Caption.Parse(text).Count != cues.Count) throw new InvalidDataException("Review cue breaks.");
            await File.WriteAllTextAsync(dialog.FileName, text, Encoding.UTF8); Status.Text = "Saved " + dialog.FileName;
        });
    }
    void NextWarning(object sender, RoutedEventArgs e)
    {
        var next = cues.Skip(List.SelectedIndex + 1).Concat(cues.Take(List.SelectedIndex + 1)).FirstOrDefault(c => c.Uncertain);
        if (next == null) { Status.Text = "No low-confidence cues marked. Review the text and timings before export."; return; }
        List.SelectedItem = next;
        List.ScrollIntoView(next);
    }
    void Choose(object sender, SelectionChangedEventArgs e)
    {
        Frame.Source = null;
        if (List.SelectedItem is Caption c) { Original.Text = c.Original; Edit.Text = c.Text; Status.Text = c.Timing; }
    }
    void Change(object sender, TextChangedEventArgs e)
    {
        Overlay.Text = Edit.Text;
        if (List.SelectedItem is Caption c) c.Text = Edit.Text.Replace("\r", "");
    }
    async void Shift(object sender, RoutedEventArgs e) => await Work(() =>
    {
        Caption.Adjust(cues, long.Parse(Offset.Text), long.Parse(Drift.Text));
        List.Items.Refresh(); Frame.Source = null; Offset.Text = Drift.Text = "0"; Status.Text = "Timing updated.";
        return Task.CompletedTask;
    });
    async void PreviewCue(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        if (List.SelectedItem is not Caption c) throw new InvalidDataException("Choose a cue.");
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".jpg");
        try
        {
            await Tool(tools.FfmpegDetected, "-v", "error", "-nostdin", "-ss", (c.Start * 1000) + "us", "-i", SourceFile, "-frames:v", "1", "-vf", "scale=900:-2", path);
            using var stream = File.OpenRead(path);
            Frame.Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Status.Text = c.Timing;
        }
        finally { File.Delete(path); }
    });
}
