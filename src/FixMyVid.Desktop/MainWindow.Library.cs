using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private bool _technical;

    private void HeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (PlaybackTarget is null) return;
        var compact = e.NewSize.Width < 1370;
        var narrow = e.NewSize.Width < 1190;
        foreach (ListBoxItem item in WorkspaceNavigation.Items)
        {
            if (item.Content is StackPanel panel) panel.Children[0].Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            item.Padding = new Thickness(narrow ? 7 : 12, 0, narrow ? 7 : 12, 0);
        }
        StationLabel.Text = compact ? "Subtitles" : "Subtitle Station";
        BrandLabel.Visibility = WorkflowLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        PlaybackTarget.Width = narrow ? 211 : 248;
    }

    private void ApplyWorkspaceLayout()
    {
        if (!_workspaceReady) return;
        var files = FileWorkspace.Visibility == Visibility.Visible;
        var library = _workspaceArea == WorkspaceArea.Conversion;
        var wideEditor = !library || _conversionEditor.IsSpecialized;
        var loaded = Library.Items.Count > 0;
        var inspector = files && loaded;
        FileInspector.Visibility = inspector ? Visibility.Visible : Visibility.Collapsed;
        InspectorColumn.MinWidth = inspector ? wideEditor ? 608 : 400 : 0;
        InspectorColumn.Width = inspector ? new GridLength(wideEditor ? 1.65 : .74, GridUnitType.Star) : new GridLength(0);
        OpenFolderLabel.Visibility = wideEditor ? Visibility.Collapsed : Visibility.Visible;
        AnalyzeButton.Visibility = _selectedFolder is not null ? Visibility.Visible : Visibility.Collapsed;
        FileFilters.Visibility = loaded || _selectedFolder is not null ? Visibility.Visible : Visibility.Collapsed;
        ChooseFolderButton.Visibility = loaded || _busy ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceTitle.Visibility = LibraryCount.Visibility = loaded || _selectedFolder is not null ? Visibility.Visible : Visibility.Collapsed;

        AutomationButton.IsEnabled = !_busy && !HasInlineTool;
        ConvertButton.Visibility = inspector ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Density_Click(object sender, RoutedEventArgs e)
    {
        _technical = !_technical;
        FilesGrid.HeadersVisibility = _technical ? DataGridHeadersVisibility.Column : DataGridHeadersVisibility.None;
        ScrollViewer.SetHorizontalScrollBarVisibility(FilesGrid, _technical ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled);
        FilesGrid.RowHeight = _technical ? 38 : 76;
        PosterColumn.Visibility = _technical ? Visibility.Collapsed : Visibility.Visible;
        foreach (var column in FilesGrid.Columns.Skip(2))
            column.Visibility = _technical ? Visibility.Visible : Visibility.Collapsed;
        DensityButton.ToolTip = _technical ? "Show video list" : "Show technical table";
        ReloadStills();
        DensityIcon.Data = (Geometry)FindResource(_technical ? "IconFilm" : "IconTable");
        if (FilesGrid.SelectedItem is { } selected) FilesGrid.ScrollIntoView(selected);
    }

    private void RenderPlan(LibrarySelection batch, List<AnalysisItem> selection, List<AnalysisItem> targets, string action, string? folder)
    {
        var conversion = _workspaceArea == WorkspaceArea.Conversion;
        var simple = conversion && !_conversionEditor.IsSpecialized;
        var single = selection.Count == 1;
        var focused = batch.Focus;
        var showPlan = simple && selection.Count > 0;
        var plan = showPlan ? OutputPlan.Describe(selection, targets, action) : null;

        PlanSource.Text = single ? selection[0].RelativePath : $"{selection.Count} marked videos";
        PlanSource.ToolTip = single ? selection[0].FilePath : null;
        PlanSource.Visibility = selection.Count > 0 && (simple || _workspaceArea == WorkspaceArea.WebExport) ? Visibility.Visible : Visibility.Collapsed;
        PlanTitle.Text = batch.Hidden > 0 || batch.HasErrors ? "Batch paused" :
            selection.Count == 0 ? focused?.Status == "ERROR" ? "Unable to read this video" : "Select a video" :
            plan?.Title ?? _workspaceArea switch
            {
                WorkspaceArea.Split => "Split video",
                WorkspaceArea.WebExport => "Export for the web",
                WorkspaceArea.Restoration => "Restore video",
                _ => action == "CROP_BARS" ? "Crop black bars" : "Normalize loudness"
            };
        PlanReason.Text = batch.Hidden > 0 || batch.HasErrors ? BatchStatus.Text :
            selection.Count == 0 ? focused?.Status == "ERROR" ? string.Join(" ", focused.Reasons ?? []) :
                "Choose a video from the library." :
            selection.Count > 1 && !simple ? "Clear the batch and choose one video to use this tool." : plan?.Reason ?? "";
        PlanReason.Visibility = PlanReason.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        TrackPlan.Visibility = simple && single ? Visibility.Visible : Visibility.Collapsed;
        BatchPlan.Text = plan?.Groups ?? "";
        BatchPlan.Visibility = BatchPlan.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (plan is not null && single)
        {
            var file = selection[0];
            var impact = CopyImpact.For(file, plan.Effective);
            SetTrack(SourceVideo, PlanVideo, file.VideoSummary, plan.Video, file.PendingTracks?.VideoPositions);
            SetTrack(SourceAudio, PlanAudio, file.AudioCodecs, plan.Audio, file.PendingTracks?.AudioPositions);
            SetTrack(SourceSubtitles, PlanSubtitles, file.SubtitleCodecs, plan.Subtitles, file.PendingTracks?.SubtitlePositions);
            SourceSize.Text = CopyImpact.Size(file.SourceBytes);
            PlanSize.Text = impact.Estimate;
            PlanSize.ToolTip = impact.Note;
            EncodingSummary.Text = impact.Summary;
            foreach (var (kind, label) in new[] { ("video", SourceVideo), ("audio", SourceAudio), ("subtitle", SourceSubtitles) })
            {
                var details = file.StreamFacts.Where(t => t.Kind == kind).Select((t, i) => $"#{i + 1}  {t.Language} · {t.Codec}").ToArray();
                label.ToolTip = details.Length > 0 ? string.Join("\n", details) : null;
                if (details.Length > 1) label.Text = $"{details.Length} tracks · " + label.Text;
            }
        }
        EditorHost.Visibility = single || (conversion && selection.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
        var staged = selection.Count(item => item.PendingTracks != null);
        TrackNotice.Visibility = ClearTracks.Visibility = staged > 0 && simple ? Visibility.Visible : Visibility.Collapsed;
        TrackNotice.Text = single && selection[0].PendingTracks is { } edit
            ? $"Pending · {edit.VideoPositions.Count} video · {edit.AudioPositions.Count} audio · {edit.SubtitlePositions.Count} subtitle tracks" + (edit.ToSrt ? " → SRT" : "")
            : $"Pending track edits on {staged} videos";
        if (conversion && (!simple || _conversionEditor.CreatesSceneChapters) && selection.Any(f => f.PendingTracks != null || f.Extras != null))
        {
            TrackNotice.Visibility = Visibility.Visible;
            TrackNotice.Text = "This standalone tool uses the source directly. Your pending edits remain saved for the next fix.";
        }
        ContextTools.Visibility = simple && !_conversionEditor.CreatesSceneChapters && selection.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailsContent.Header = single && selection[0] == focused ? "Source details" : "Focused file details";
        ActionFooter.Visibility = (single || simple) && (!simple || targets.Count > 0) && selection.Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        DestinationCaption.Text = plan?.FileName is not null ? "Expected copy beside the original" :
            simple && targets.Count > 1 ? "Save copies" : "Destination";
        var besideSource = single && folder is not null &&
            string.Equals(System.IO.Path.GetDirectoryName(selection[0].FilePath), folder, StringComparison.OrdinalIgnoreCase);
        OutputLocationText.Text = plan?.FileName ?? (besideSource ? $"Beside {selection[0].FileName}" : folder ?? "Beside the original");
        OutputLocationText.ToolTip = plan?.FileName is null ? folder ?? OutputLocationText.Text :
            $"{folder}\nPreview commands to check the available file name.";
    }

    private void SetTrack(TextBlock before, TextBlock after, string source, string plan, IReadOnlyList<int>? kept)
    {
        before.Text = AnalysisItem.HasTrack(source) ? source : "None";
        var parts = plan.Split("  →  ");
        var result = parts.Length == 2 ? parts[1] : plan.EndsWith("  ·  Copy") ? "Copy" : plan;
        if (kept != null && before.Text != "None" && result != "Remove")
            result = kept.Count == 0 ? "Remove" : result + " · " + string.Join(", ", kept.Select(i => $"#{i + 1}"));
        after.Text = result;
        after.Foreground = (Brush)FindResource(parts.Length > 1 || kept != null ? "Accent" : "TextPrimary");
    }
}
