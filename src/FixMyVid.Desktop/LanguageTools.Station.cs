using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace FixMyVid.Next;

public partial class LanguageTools
{
    string? video;
    LanguageTrack? loaded;
    long sourceStamp;
    bool dirty, selecting;
    readonly Stack<(long Start, long End)[]> undo = new();
    string Code => OcrLanguage.SelectedIndex switch { 1 => "eng", 2 => "spa", _ => loaded?.Lang ?? Caption.Guess(Caption.Render(cues)) };
    DirectoryInfo Temp => scratch ??= Directory.CreateTempSubdirectory("FixMyVid-station-");
    string TempPath(string ext) => Path.Combine(Temp.FullName, Guid.NewGuid() + ext);
    bool Discard() => !dirty || MessageBox.Show(this, "Discard your unexported subtitle changes?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    async Task SetSource(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            Status.Text = "Open a video or import SRT, WebVTT, ASS or SSA. OCR includes English and Spanish.";
            return;
        }
        var tracks = await Probe(path);
        if (!tracks.Any(t => t.Kind == "video")) throw new InvalidDataException("Choose a video.");
        StopClip();
        video = path; sourceStamp = File.GetLastWriteTimeUtc(path).Ticks;
        Heading.Text = "Subtitle Station   /   " + Path.GetFileName(path);
        Tracks.ItemsSource = tracks.Where(t => t.Kind == "subtitle").ToArray();
        Tracks.SelectedIndex = 0;
        if (loaded != null) Display([]); else if (List.SelectedItem is Caption) RequestStill();
        Frame.Source = null;
        Status.Text = "Load a track or import a subtitle file. OCR includes English and Spanish.";
    }
    async void OpenVideo(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Video|*.mkv;*.mp4;*.avi;*.mov;*.webm;*.ts;*.m4v|All files|*.*" };
        if ((loaded == null || Discard()) && dialog.ShowDialog(this) == true) await Work(() => SetSource(dialog.FileName));
    }
    internal void Display(List<Caption> result, LanguageTrack? track = null)
    {
        StopClip(); undo.Clear(); loaded = track; dirty = false; cues = result; List.ItemsSource = cues; List.SelectedIndex = 0;
        ApplyButton.Content = track == null ? "Apply · Add SRT to copy" : $"Apply · Replace track {track.Index + 1} in copy";
        var language = Caption.Guess(Caption.Render(cues));
        Summary.Text = $"{cues.Count} {(cues.Count == 1 ? "cue" : "cues")} · {cues.Count(c => c.Uncertain)} flagged" + (language == "und" ? "" : $" · {language} estimated");
        if (cues.Count == 0) { Original.Clear(); Edit.Clear(); StartBox.Clear(); EndBox.Clear(); }
        Status.Text = "Edit the right column. Set times applies In and Out to this line. Export or apply before closing.";
    }
    async void LoadTrack(object sender, RoutedEventArgs e)
    {
        if (!Discard()) return;
        await Work(async () =>
        {
            if (Tracks.SelectedItem is not LanguageTrack t) throw new InvalidDataException("Choose an embedded subtitle track.");
            if (t.Image && OcrLanguage.SelectedIndex != 0) t = t with { Lang = Code };
            var result = t.Image ? await Recognize(t) : Caption.Parse(await Tool(tools.FfmpegDetected, "-v", "error", "-nostdin", "-i", SourceFile, "-map", $"0:s:{t.Index}", "-f", "srt", "pipe:1"));
            Display(result, t);
        });
    }
    async void Import(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Subtitles|*.srt;*.vtt;*.ass;*.ssa" };
        if (!Discard() || dialog.ShowDialog(this) != true) return;
        await Work(async () =>
        {
            var input = dialog.FileName;
            var text = await File.ReadAllTextAsync(input, new UTF8Encoding(false, true));
            if (!input.EndsWith(".srt", StringComparison.OrdinalIgnoreCase))
                text = await Tool(tools.FfmpegDetected, "-nostdin", "-v", "error", "-protocol_whitelist", "file", "-i", input, "-map", "0:s:0", "-f", "srt", "pipe:1");
            Display(Caption.Parse(text));
        });
    }
    string ValidText()
    {
        var text = Caption.Render(cues);
        if (cues.Count == 0 || cues.Any(c => string.IsNullOrWhiteSpace(c.Text)) || Caption.Parse(text).Count != cues.Count)
            throw new InvalidDataException("Review empty lines and cue breaks.");
        return text;
    }
    async void Export(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "SubRip|*.srt|WebVTT|*.vtt|ASS|*.ass", FileName = "subtitles-edited" };
        if (dialog.ShowDialog(this) != true) return;
        await Work(async () =>
        {
            var ext = Path.GetExtension(dialog.FileName).ToLowerInvariant();
            if (ext is not (".srt" or ".ass" or ".vtt")) throw new InvalidDataException("Choose SRT, ASS or VTT.");
            if (string.Equals(dialog.FileName, SourceFile, StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a new file.");
            var file = TempPath(".srt");
            await File.WriteAllTextAsync(file, ValidText(), Encoding.UTF8);
            if (ext != ".srt")
            {
                var target = TempPath(ext);
                await Tool(tools.FfmpegDetected, "-nostdin", "-v", "error", "-i", file, target);
                file = target;
            }
            File.Copy(file, dialog.FileName, true);
            dirty = false; Status.Text = "Saved " + dialog.FileName;
        });
    }
    async void ApplyVideo(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(SourceFile)) { Status.Text = "Open a video before applying."; return; }
        var dialog = new SaveFileDialog { Filter = "New Matroska copy|*.mkv", InitialDirectory = Path.GetDirectoryName(SourceFile), FileName = Path.GetFileNameWithoutExtension(SourceFile) + "_fixed.mkv", Title = loaded == null ? "Add a new SRT track" : "Replace subtitle " + (loaded.Index + 1) + " with edited SRT" };
        if (dialog.ShowDialog(this) != true) return;
        await Work(async () =>
        {
            if (File.GetLastWriteTimeUtc(SourceFile).Ticks != sourceStamp) throw new InvalidDataException("Video changed. Reopen before applying.");
            await Mux(dialog.FileName);
            dirty = false; Status.Text = "Created " + dialog.FileName;
        });
    }
    internal async Task Mux(string target)
    {
        if (File.Exists(target) || !target.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a new MKV filename.");
        var partial = target + "." + Guid.NewGuid() + ".mkv";
        var srt = TempPath(".srt");
        await File.WriteAllTextAsync(srt, ValidText(), Encoding.UTF8);
        var before = await Probe(SourceFile);
        var count = before.Count(t => t.Kind == "subtitle");
        int slot = loaded?.Index ?? count;
        List<string> args = ["-nostdin", "-v", "error", "-n", "-i", SourceFile, "-i", srt, "-map", "0:v", "-map", "0:a?"];
        for (int i = 0; i < count + (loaded == null ? 1 : 0); i++) args.AddRange(["-map", i == slot ? "1:s:0" : $"0:s:{i}"]);
        args.AddRange(["-map", "0:t?", "-c", "copy", $"-metadata:s:s:{slot}", "language=" + Code]);
        if (loaded != null)
        {
            args.AddRange([$"-metadata:s:s:{slot}", "title=" + loaded.Name]);
            if (loaded.Forced || loaded.Sdh) args.AddRange([$"-disposition:s:{slot}", loaded.Forced ? (loaded.Sdh ? "forced+hearing_impaired" : "forced") : "hearing_impaired"]);
        }
        args.Add(partial);
        try
        {
            await Tool(tools.FfmpegDetected, args.ToArray());
            var after = await Probe(partial);
            foreach (var kind in new[] { "video", "audio", "attachment" })
                if (before.Count(t => t.Kind == kind) != after.Count(t => t.Kind == kind)) throw new InvalidDataException("Stream count changed.");
            if (after.Count(t => t.Kind == "subtitle") != count + (loaded == null ? 1 : 0)) throw new InvalidDataException("Subtitle count changed.");
            var check = Caption.Parse(await Tool(tools.FfmpegDetected, "-v", "error", "-i", partial, "-map", $"0:s:{slot}", "-f", "srt", "pipe:1"));
            if (check.Count != cues.Count || check.Where((c, i) => Math.Abs(c.Start - cues[i].Start) > 40 || Math.Abs(c.End - cues[i].End) > 40).Any()) throw new InvalidDataException("Subtitle timing changed. Copy discarded.");
            File.Move(partial, target);
        }
        finally { File.Delete(partial); }
    }
    void Choose(object sender, SelectionChangedEventArgs e)
    {
        stillRequest++; StopClip(); Frame.Source = null;
        if (List.SelectedItem is not Caption c) return;
        selecting = true; Original.Text = c.Original; Edit.Text = c.Text; selecting = false;
        StartBox.Text = Caption.Time(c.Start); EndBox.Text = Caption.Time(c.End); Status.Text = c.Timing;
        Overlay.Text = c.Text; List.ScrollIntoView(c); RequestStill();
    }
    void Change(object sender, TextChangedEventArgs e)
    {
        if (selecting || List.SelectedItem is not Caption c) return;
        c.Text = Edit.Text.Replace("\r", ""); dirty = true;
        if (Player.Source == null) Overlay.Text = c.Text;
        c.Refresh();
    }
    void SearchKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        FindNext(sender, e);
    }
    void FindNext(object sender, RoutedEventArgs e)
    {
        var term = Search.Text.Trim();
        if (term.Length == 0) { Search.Focus(); Status.Text = "Enter words or a timestamp to find a cue."; return; }
        for (int step = 1; step <= cues.Count; step++)
        {
            int index = (List.SelectedIndex + step) % cues.Count;
            var cue = cues[index];
            if (!cue.Text.Contains(term, StringComparison.CurrentCultureIgnoreCase) && !cue.Timing.Contains(term)) continue;
            List.SelectedIndex = index;
            List.ScrollIntoView(cue);
            Status.Text = $"Cue {index + 1} of {cues.Count} · {cue.Timing}";
            return;
        }
        Status.Text = "No matching cue.";
    }
    void CheckedCue(object sender, RoutedEventArgs e) { if (List.SelectedItem is Caption c) { c.Uncertain = false; c.Refresh(); Summary.Text = $"{cues.Count} cues · {cues.Count(x => x.Uncertain)} flagged"; } }
    void Navigate(object sender, RoutedEventArgs e) { if (cues.Count > 0) List.SelectedIndex = Math.Clamp(List.SelectedIndex + int.Parse((string)((Button)sender).Tag), 0, cues.Count - 1); }
    void Timing(Action<Caption> edit, bool save = true)
    {
        if (List.SelectedItem is not Caption c) return;
        var old = cues.Select(x => (x.Start, x.End)).ToArray();
        try
        {
            edit(c);
            if (c.Start < 0 || c.End <= c.Start || c.End >= 86400000 || cues.Zip(cues.Skip(1)).Any(pair => pair.First.Start > pair.Second.Start))
                throw new InvalidDataException("Keep positive durations and chronological start times.");
            if (save) undo.Push(old);
            foreach (var cue in cues) cue.Refresh();
            dirty = true;
            StartBox.Text = Caption.Time(c.Start); EndBox.Text = Caption.Time(c.End); Status.Text = c.Timing;
            if (Player.Source == null) { Frame.Source = null; RequestStill(); }
            int i = List.SelectedIndex;
            if ((i > 0 && cues[i - 1].End > c.Start) || (i + 1 < cues.Count && c.End > cues[i + 1].Start)) Status.Text = "Timing overlaps an adjacent cue.";
        }
        catch (Exception ex) { RestoreTimes(old); Status.Text = ex.Message; }
    }
    void RestoreTimes((long Start, long End)[] data) { for (int i = 0; i < data.Length; i++) (cues[i].Start, cues[i].End) = data[i]; }
    void UndoTiming(object sender, RoutedEventArgs e) { if (undo.Count > 0) Timing(_ => RestoreTimes(undo.Pop()), false); }
    void Shift(object sender, RoutedEventArgs e) => Timing(_ => { Caption.Adjust(cues, long.Parse(Offset.Text), long.Parse(Drift.Text)); Offset.Text = Drift.Text = "0"; });
    void SetTimes(object sender, RoutedEventArgs e) => Timing(c => (c.Start, c.End) = (Caption.Millis(StartBox.Text), Caption.Millis(EndBox.Text)));
    void Nudge(object sender, RoutedEventArgs e) => Timing(c => { long ms = long.Parse((string)((Button)sender).Tag); c.Start += ms; c.End += ms; });
}