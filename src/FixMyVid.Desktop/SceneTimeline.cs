using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FixMyVid.Next;

public sealed class SceneTimeline : FrameworkElement
{
    readonly BitmapSource?[] frames = new BitmapSource[7];
    internal bool HasThumbnails => frames.All(f => f != null);
    Slider? start, end, drag;
    Func<double, CancellationToken, Task<byte[]>>? reader;
    CancellationTokenSource? loading;
    public SceneTimeline()
    {
        Height = 46;
        Margin = new Thickness(0, 5, 0, 6);
        Cursor = Cursors.Hand;
        Loaded += (_, _) => LoadFrames();
        Unloaded += (_, _) => loading?.Cancel();
        LostMouseCapture += (_, _) => drag = null;
    }
    internal void Attach(Slider first, Slider? last, Func<double, CancellationToken, Task<byte[]>>? read)
    {
        if (start != null) start.ValueChanged -= Refresh;
        if (end != null) end.ValueChanged -= Refresh;
        start = first; end = last; reader = read;
        start.ValueChanged += Refresh;
        if (end != null) end.ValueChanged += Refresh;
        ToolTip = end == null ? "Click or drag to choose the scene" : "Drag the nearest boundary · Shift for Out · Ctrl for In";
        Array.Clear(frames);
        InvalidateVisual(); if (IsLoaded) LoadFrames();
    }
    void Refresh(object sender, RoutedPropertyChangedEventArgs<double> e) => InvalidateVisual();
    async void LoadFrames()
    {
        loading?.Cancel();
        if (reader is not { } read || start is null || start.Maximum <= 0) return;
        var duration = start.Maximum;
        using var request = new CancellationTokenSource();
        loading = request;
        try
        {
            await Task.Delay(280, request.Token);
            for (int i = 0; i < frames.Length; i++)
            {
                if (frames[i] != null) continue;
                double time = Math.Min(duration * (i + .5) / frames.Length, Math.Max(0, duration - .12));
                var bytes = await Task.Run(() => read(time, request.Token), request.Token);
                if (bytes.Length == 0) bytes = await Task.Run(() => read(Math.Max(0, time - .75), request.Token), request.Token);
                request.Token.ThrowIfCancellationRequested();
                using var stream = new MemoryStream(bytes);
                var frame = new BitmapImage();
                frame.BeginInit(); frame.DecodePixelWidth = 180; frame.CacheOption = BitmapCacheOption.OnLoad;
                frame.StreamSource = stream; frame.EndInit(); frame.Freeze(); frames[i] = frame;
                InvalidateVisual();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!request.IsCancellationRequested) ToolTip = "Thumbnails unavailable · " + ex.Message; }
        finally { if (loading == request) loading = null; }
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, h));
        for (int i = 0; i < frames.Length; i++)
            if (frames[i] is { } frame) dc.DrawImage(frame, new Rect(w * i / frames.Length, 0, Math.Max(0, w / frames.Length - 1), h));
        if (start == null || start.Maximum <= 0) return;
        double a = w * start.Value / start.Maximum, b = end == null ? a : w * end.Value / start.Maximum;
        var pen = new Pen((Brush)FindResource("Accent"), 2);
        if (end != null)
        {
            var shade = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0));
            dc.DrawRectangle(shade, null, new Rect(0, 0, a, h));
            dc.DrawRectangle(shade, null, new Rect(b, 0, Math.Max(0, w - b), h));
            if (b > a) dc.DrawRectangle(null, pen, new Rect(a, 1, b - a, h - 2));
        }
        foreach (double x in new[] { a, b }) dc.DrawRectangle(pen.Brush, null, new Rect(Math.Clamp(x - 2, 0, Math.Max(0, w - 4)), 0, 4, h));
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (start == null || ActualWidth <= 0) return;
        double t = e.GetPosition(this).X / ActualWidth * start.Maximum;
        drag = end != null && (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ||
            !Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && Math.Abs(t - end.Value) < Math.Abs(t - start.Value)) ? end : start;
        CaptureMouse(); Move(e); e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Move(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) ReleaseMouseCapture(); }
    void Move(MouseEventArgs e)
    {
        if (drag == null || start == null || ActualWidth <= 0) return;
        double t = Math.Round(Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1) * start.Maximum, 3);
        if (end != null) t = drag == end ? Math.Max(start.Value + .001, t) : Math.Min(end.Value - .001, t);
        drag.Value = Math.Clamp(t, 0, drag.Maximum);
    }
}