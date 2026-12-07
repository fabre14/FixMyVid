using System.Windows;

namespace FixMyVid.Next;

public partial class RestorationWindow
{
    private async void DetectCrop_Click(object sender, RoutedEventArgs e)
    {
        if (_job is not null) return;
        using var job = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        _job = job;
        ApplyCropCheck.IsChecked = false;
        _detectedCrop = null;
        Options.IsEnabled = SampleButton.IsEnabled = StartButton.IsEnabled = false;
        CancelButton.Content = "Cancel job";
        CropHint.Text = "Checking three interior sections…";
        try
        {
            _detectedCrop = await _engine.DetectCropAsync(_source, _media, job.Token);
            CropHint.Text = _detectedCrop is { } crop
                ? $"{crop.Width} × {crop.Height} · {_media.Width - crop.Width} horizontal and {_media.Height - crop.Height} vertical pixels removed. Origin ({crop.X}, {crop.Y}). Review a sample before converting."
                : "No consistent crop across the sampled sections.";
        }
        catch (OperationCanceledException) { CropHint.Text = "Detection cancelled or timed out."; }
        catch (Exception ex) { CropHint.Text = $"Could not detect black bars. {ex.Message}"; }
        finally
        {
            _job = null;
            Options.IsEnabled = true;
            CancelButton.Content = "Close";
            UpdateOptions();
        }
    }
}
