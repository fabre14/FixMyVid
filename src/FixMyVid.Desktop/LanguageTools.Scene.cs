using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FixMyVid.Next;

public partial class LanguageTools
{
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(35) };
    long sceneStart;
    int stillRequest;
    string? clip;
    bool updating, paused;
    void SceneOpened(object sender, RoutedEventArgs e)
    {
        if (!Player.NaturalDuration.HasTimeSpan) return;
        SceneSeek.Maximum = Player.NaturalDuration.TimeSpan.TotalMilliseconds;
        SceneSeek.IsEnabled = true;
    }
    void PauseScene(object sender, RoutedEventArgs e)
    {
        if (!SceneSeek.IsEnabled) return;
        paused = !paused;
        if (paused) Player.Pause(); else Player.Play();
        PauseButton.Content = paused ? "Resume" : "Pause";
    }
    void SeekScene(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!updating && SceneSeek.IsEnabled) Player.Position = TimeSpan.FromMilliseconds(e.NewValue);
    }
    void MarkHere(object sender, RoutedEventArgs e)
    {
        if (!SceneSeek.IsEnabled) { Status.Text = "Play a scene first."; return; }
        long ms = sceneStart + (long)Player.Position.TotalMilliseconds;
        Timing(c => { if ((string)((FrameworkElement)sender).Tag == "in") c.Start = ms; else c.End = ms; });
    }
    void StopClick(object sender, RoutedEventArgs e) => StopClip();
    void StopClip()
    {
        Player.Visibility = Visibility.Collapsed;
        SceneSeek.IsEnabled = false; SceneSeek.Value = 0; paused = false; PauseButton.Content = "Pause"; timer.Stop(); timer.Tick -= Tick; Player.Close(); Player.Source = null; ClockLabel.Text = "";
        Overlay.Text = (List.SelectedItem as Caption)?.Text ?? "";
        try { if (clip != null) File.Delete(clip); } catch (IOException) { }
        clip = null;
    }
    void Tick(object? sender, EventArgs e)
    {
        long ms = sceneStart + (long)Player.Position.TotalMilliseconds;
        updating = true; SceneSeek.Value = ms - sceneStart; updating = false;
        ClockLabel.Text = Caption.Time(ms);
        Overlay.Text = string.Join("\n", cues.Where(c => c.Start <= ms && ms < c.End).Select(c => c.Text));
    }
    void Ended(object sender, RoutedEventArgs e)
    {
        if (Loop.IsChecked == true) { Player.Position = TimeSpan.Zero; Player.Play(); } else StopClip();
    }
    void PlaybackError(object sender, ExceptionRoutedEventArgs e) { StopClip(); Status.Text = e.ErrorException.Message; }
    async void RequestStill()
    {
        var id = ++stillRequest;
        if (!File.Exists(SourceFile) || List.SelectedItem is not Caption c) return;
        await Task.Delay(180);
        if (id != stillRequest || !IsVisible) return;
        var path = TempPath(".jpg");
        try
        {
            await Tool(tools.FfmpegDetected, "-v", "error", "-nostdin", "-ss", (c.Start * 1000) + "us", "-i", SourceFile, "-frames:v", "1", "-vf", "scale=900:-2", path);
            if (id != stillRequest) return;
            using var stream = File.OpenRead(path);
            Frame.Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
        catch (Exception ex) { if (id == stillRequest) Status.Text = ex.Message; }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }
    internal async Task<string> MakeClip(Caption c)
    {
        sceneStart = Math.Max(0, c.Start - 1500);
        var path = TempPath(".mp4");
        await Tool(tools.FfmpegDetected, "-v", "error", "-nostdin", "-ss", sceneStart + "ms", "-i", SourceFile, "-t", Math.Min(30000, c.End + 1500 - sceneStart) + "ms", "-map", "0:v:0", "-map", "0:a:0?", "-vf", "scale=854:-2", "-c:v", "libx264", "-preset", "veryfast", "-pix_fmt", "yuv420p", "-c:a", "aac", "-ac", "2", path);
        return path;
    }
    async void PreviewCue(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        if (List.SelectedItem is not Caption c || !File.Exists(SourceFile)) throw new InvalidDataException("Open a video and choose a cue.");
        StopClip();
        clip = await MakeClip(c);
        Player.Visibility = Visibility.Visible;
        Player.Source = new Uri(clip);
        Player.Play(); timer.Tick += Tick; timer.Start();
        Status.Text = "Scene preview · first audio track if present · up to 30 seconds";
    });
}