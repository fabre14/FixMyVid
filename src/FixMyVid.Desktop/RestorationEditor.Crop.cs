using System.Windows;

namespace FixMyVid.Next;

public partial class RestorationEditor
{
    private async void DetectCrop_Click(object sender, RoutedEventArgs e)
    {
        if (_job is not null) return;
        using var job = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        _job = job;
        ApplyCropCheck.IsChecked = false;
        _workspace.DetectedCrop = null;
        ForegroundChanged?.Invoke(true);
        Options.IsEnabled = PresetsButton.IsEnabled = false;
        SetCanRun(false);
        CropHint.Text = "Checking three interior sections…";
        try
        {
            _workspace.DetectedCrop = await _engine.DetectCropAsync(_source, _media, job.Token);
            CropHint.Text = _workspace.CropSummary;
        }
        catch (OperationCanceledException) { CropHint.Text = "Detection cancelled or timed out."; }
        catch (Exception ex) { CropHint.Text = $"Could not detect black bars. {ex.Message}"; }
        finally
        {
            _job = null;
            ForegroundChanged?.Invoke(false);
            Options.IsEnabled = PresetsButton.IsEnabled = true;
            UpdateOptions();
        }
    }
}
