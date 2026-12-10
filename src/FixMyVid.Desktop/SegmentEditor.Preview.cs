using System.IO;
using System.Windows.Media.Imaging;

namespace FixMyVid.Next;

public partial class SegmentEditor
{
    internal Func<double, CancellationToken, Task<byte[]>>? FrameRequested { get; set; }
    private CancellationTokenSource? _preview;
    private bool _previewOut;

    private async void RefreshFrame(bool isOut, double? seconds)
    {
        _previewOut = isOut;
        var previous = _preview;
        _preview = null;
        if (previous is not null) _ = previous.CancelAsync();
        FrameImage.Source = null;
        FrameCaption.Text = isOut ? "Out reference" : "In reference";
        FrameStatus.Text = seconds.HasValue ? "Frame unavailable" : "No frame selected";
        if (!IsLoaded || !IsEnabled || !Manual || !HasDuration || seconds is not double position ||
            position < 0 || position > _duration || FrameRequested is not { } read) return;

        using var operation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _preview = operation;
        FrameStatus.Text = "Reading frame…";
        // An Out positioned at EOF has no frame at that timestamp.
        if (position == _duration) position = Math.Max(0, _duration - 0.1);
        try
        {
            await Task.Delay(170, operation.Token);
            var bytes = await Task.Run(() => read(position, operation.Token), operation.Token);
            if (operation.IsCancellationRequested || bytes.Length == 0) return;
            using var stream = new MemoryStream(bytes, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            FrameImage.Source = image;
            FrameStatus.Text = "";
            FrameCaption.Text = $"{(isOut ? "Out" : "In")} · {FormatRange(position)}";
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or InvalidOperationException or
            System.ComponentModel.Win32Exception or FormatException or NotSupportedException or UnauthorizedAccessException)
        {
            // Preview failure does not invalidate a valid cut.
        }
        finally
        {
            if (ReferenceEquals(_preview, operation))
            {
                _preview = null;
                if (FrameImage.Source is null) FrameStatus.Text = "Frame unavailable";
            }
        }
    }

    private void RefreshCurrentFrame()
    {
        var field = _previewOut ? OutTime : InTime;
        RefreshFrame(_previewOut, ReadTime(field.Text, out var time) ? time.TotalSeconds : null);
    }
}
