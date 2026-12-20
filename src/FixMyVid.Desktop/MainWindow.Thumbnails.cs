using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace FixMyVid.Next;

public partial class MainWindow
{
    // Only realized rows request a frame. A recycled row must never show its previous source.
    internal LibraryStills Stills { get; } = new();
    private readonly Dictionary<Image, CancellationTokenSource> _requests = [];
    private readonly HashSet<Image> _realized = [];

    private void Still_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is Image image && _realized.Add(image)) RequestStill(image);
    }

    private void Still_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Image image) return;
        _realized.Remove(image);
        CancelStill(image);
    }

    private void Still_Changed(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Image image && _realized.Contains(image)) RequestStill(image);
    }

    private void PreviewStills_Click(object sender, RoutedEventArgs e)
    {
        FilesGrid.Resources["ThumbnailVisibility"] = PreviewStills.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        if (!PreviewStills.IsChecked) Stills.Clear();
        ReloadStills();
    }

    private void ReloadStills()
    {
        foreach (var image in _realized) RequestStill(image);
    }

    private void CancelStill(Image image)
    {
        if (_requests.Remove(image, out var request)) request.Cancel();
        image.Source = null;
    }

    private async void RequestStill(Image image)
    {
        CancelStill(image);
        if (FileWorkspace.Visibility != Visibility.Visible || !PreviewStills.IsChecked || _technical || image.DataContext is not AnalysisItem { Status: not "ERROR" } item) return;
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        _requests[image] = request;
        try
        {
            var frame = await Stills.GetAsync(item, request.Token);
            if (!request.IsCancellationRequested && ReferenceEquals(image.DataContext, item)) image.Source = frame;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally
        {
            if (_requests.GetValueOrDefault(image) == request) _requests.Remove(image);
        }
    }
}

internal sealed class LibraryStills
{
    private readonly SemaphoreSlim _decoder = new(1, 1);
    private readonly Dictionary<AnalysisItem, BitmapSource> _cache = [];
    private readonly Queue<AnalysisItem> _order = new();
    private RestorationEngine? _engine;

    public void Configure(string? ffmpeg)
    {
        Clear();
        _engine = ffmpeg is null ? null : new RestorationEngine(ffmpeg, "");
    }

    public void Clear()
    {
        _cache.Clear();
        _order.Clear();
    }

    public async Task<BitmapSource?> GetAsync(AnalysisItem item, CancellationToken token)
    {
        if (_engine is not { } engine || string.IsNullOrEmpty(item.FilePath)) return null;
        if (_cache.TryGetValue(item, out var cached)) return cached;
        await Task.Delay(150, token);
        await _decoder.WaitAsync(token);
        try
        {
            if (_cache.TryGetValue(item, out cached)) return cached;
            var bitmap = await Task.Run(async () =>
            {
                var seconds = item.DurationSeconds is > 0 and double length ? Math.Min(length / 5, 15) : 0;
                var frame = await engine.ReadSplitFrameAsync(item.FilePath, seconds, token);
                if (frame.Length == 0) return null;
                using var buffer = new MemoryStream(frame);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = buffer;
                image.DecodePixelWidth = 168;
                image.EndInit();
                image.Freeze();
                return image;
            }, token);
            token.ThrowIfCancellationRequested();
            if (bitmap is null || _engine != engine) return null;
            if (_cache.Count >= 96) _cache.Remove(_order.Dequeue());
            _order.Enqueue(item);
            _cache[item] = bitmap;
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or NotSupportedException or FormatException or ArgumentException
            or System.Runtime.InteropServices.COMException)
        {
            return null; // Optional preview. The row still exposes the full analysis and actions.
        }
        finally { _decoder.Release(); }
    }
}
