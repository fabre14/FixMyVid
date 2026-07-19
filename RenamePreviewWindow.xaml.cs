using System.Windows;

namespace FixMyVid.Next;

public partial class RenamePreviewWindow : Window
{
    public RenamePreviewWindow(IEnumerable<RenamePreviewEntry> entries)
    {
        InitializeComponent(); var list = entries.ToList(); PreviewGrid.ItemsSource = list; SummaryText.Text = $"{list.Count(entry => entry.Status == "Ready")} de {list.Count} archivos están listos. Los omitidos no se modificarán.";
    }
    private void Apply_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed class RenamePreviewEntry { public string SourcePath { get; set; } = ""; public string SourceName { get; set; } = ""; public string TargetPath { get; set; } = ""; public string TargetName { get; set; } = ""; public string Status { get; set; } = ""; }
