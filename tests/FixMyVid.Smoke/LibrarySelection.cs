using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using FixMyVid.Next;

internal static partial class Program
{
    private static void LibrarySelectionWorkflow()
    {
        var main = new MainWindow();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object? Invoke(string method, params object[] args) => typeof(MainWindow).GetMethod(method, flags)!.Invoke(main, args);
        void Click(string name) => Invoke(name, main, new RoutedEventArgs());
        List<AnalysisItem> Selection() => (List<AnalysisItem>)Invoke("GetActionSelection")!;
        var list = main.Library.Items;
        var grid = (DataGrid)main.FindName("FilesGrid");
        var search = (TextBox)main.FindName("SearchText");
        var run = (Button)main.FindName("ConvertButton");
        ((ComboBox)main.FindName("DispatchMode")).SelectedIndex = 0;
        foreach (var name in new[] { "Alfa S01E01", "Alfa_1x02", "Beta S01E01", "Alfa S02E01", "Alfa (2020) S01E03", "Alfa S01E04" })
            list.Add(new AnalysisItem { RelativePath = name + ".mkv", Status = "AUDIO", SelectedConversionType = "AUDIO" });
        list[^1].Status = "ERROR";
        Invoke("ApplyFilter");
        grid.SelectedIndex = 0;
        Click("SelectSeason_Click");
        Check(Selection().SequenceEqual(list.Take(2)) &&
            LibraryViewModel.DetectSeason(@"One\Season 1\S01E02.mkv") != LibraryViewModel.DetectSeason(@"Two\Season 1\S01E02.mkv") &&
            LibraryViewModel.DetectSeason("S01E01.mkv") is null, "Season selection keeps the series, year, folder and season distinct and excludes errors");
        search.Text = "Beta";
        Check(grid.SelectedItem == list[2] && Selection().Count == 0 && !run.IsEnabled &&
            ((FrameworkElement)main.FindName("BatchNotice")).Visibility == Visibility.Visible,
            "A filtered-out batch cannot run on the wrong source");
        search.Text = "absent";
        Check(Selection().Count == 0 && !run.IsEnabled, "An empty search never runs hidden marks");
        search.Text = "1x02";
        Click("UseVisible_Click");
        Check(Selection().SequenceEqual([list[1]]) && run.IsEnabled, "Keep visible marks explicitly narrows the batch");
        search.Text = "Beta";
        Click("ShowBatch_Click");
        Check(Selection().Single() == grid.SelectedItem && grid.SelectedItem == list[1], "Show all restores the marked file and its inspector");
        Click("ClearSelection_Click");
        search.Text = "Beta";
        Check(Selection().Single() == list[2] && run.IsEnabled, "Clearing marks restores the focused action");
        Click("Density_Click");
        Check(grid.HeadersVisibility == DataGridHeadersVisibility.Column && grid.Columns.Skip(2).All(c => c.Visibility == Visibility.Visible)
            && grid.SelectedItem == list[2], "The compact table exposes technical columns and preserves focus");
        CaptureStudio(main, "Technical", 1360, 750);
        Click("Density_Click");
        Check(grid.HeadersVisibility == DataGridHeadersVisibility.None && grid.SelectedItem == list[2], "Return to the video list keeps the selected source");
        var dispatch = (ComboBox)main.FindName("DispatchMode");
        dispatch.SelectedIndex = 1;
        Check(Equals(run.Content, "Add to queue"), "The split action identifies the chosen dispatch mode");
        dispatch.SelectedIndex = 0;
        var navigation = (ListBox)main.FindName("WorkspaceNavigation");
        navigation.SelectedIndex = 4;
        var recipe = new QueueRecipe(JobKind.Conversion, "Alfa.mkv", ".", "test", true, Conversion: "AUDIO");
        var jobs = new QueueJob[] {
            new(Guid.NewGuid(), recipe, JobState.Running, "Converting", 47, 21),
            new(Guid.NewGuid(), recipe with { Source = "Beta.mkv" }, JobState.Pending),
            new(Guid.NewGuid(), recipe with { Source = "Gamma.mkv" }, JobState.Completed, "Completed", 100, Output: "Gamma_fixed.mkv"),
            new(Guid.NewGuid(), recipe with { Source = "Delta.mkv" }, JobState.Failed, "Source unavailable")
        };
        main.ShowQueue(new(1, false, 1, jobs), null);
        var queue = (DataGrid)main.FindName("QueueJobs");
        bool Shown(string name) => ((UIElement)main.FindName(name)).Visibility == Visibility.Visible;
        queue.SelectedIndex = 0;
        Check(Shown("CancelJob") && !Shown("RemoveJob") && !Shown("RetryJob"), "A running job offers cancellation without removal");
        queue.SelectedIndex = 1;
        Check(Shown("MoveUp") && Shown("MoveDown") && Shown("RemoveJob"), "Pending jobs offer ordering and removal");
        queue.SelectedIndex = 2;
        Check(Shown("RevealJob") && !Shown("CancelJob") && !Shown("MoveUp"), "Completed jobs reveal the actual output");
        CaptureStudio(main, "Jobs");
        queue.SelectedIndex = 3;
        Check(Shown("RetryJob") && !Shown("RevealJob"), "Failed jobs offer retry and no stale output");
        main.Close();

        string? stored = null;
        var panel = new SubtitlesPanel { AccessKey = value => Task.FromResult(!string.IsNullOrEmpty(stored = value)) };
        var keyPanel = (Expander)panel.FindName("KeyPanel");
        keyPanel.IsExpanded = true;
        Check(ReferenceEquals(keyPanel.Foreground, Application.Current.FindResource("TextPrimary")) &&
            ((TextBlock)panel.FindName("KeyStatus")).Text.Contains("No key"), "Subtitle key settings use the studio foreground and show the unconfigured state");
        var key = (PasswordBox)panel.FindName("ApiKey");
        key.Password = "test-key";
        ((Button)panel.FindName("SaveKey")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var remove = (Button)panel.FindName("RemoveKey");
        Check(key.Password.Length == 0 && stored == "test-key" && remove.IsEnabled &&
            !((TextBlock)panel.FindName("KeyStatus")).Text.Contains(stored), "Subtitle key UI clears sensitive input and displays only configuration status");
        remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(stored == "" && !remove.IsEnabled, "Subtitle key removal is available from the same panel");
    }
}
