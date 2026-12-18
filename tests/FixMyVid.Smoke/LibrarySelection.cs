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
        var list = (List<AnalysisItem>)typeof(MainWindow).GetField("_allResults", flags)!.GetValue(main)!;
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
            MainWindow.DetectSeason(@"One\Season 1\S01E02.mkv") != MainWindow.DetectSeason(@"Two\Season 1\S01E02.mkv") &&
            MainWindow.DetectSeason("S01E01.mkv") is null, "Season selection keeps the series, year, folder and season distinct and excludes errors");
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
