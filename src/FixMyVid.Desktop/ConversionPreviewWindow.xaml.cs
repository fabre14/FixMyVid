using System.Windows;

namespace FixMyVid.Next;

public partial class ConversionPreviewWindow : Window
{
    public ConversionPreviewWindow(IEnumerable<ConversionPlanItem> plans, bool canStart = false)
    {
        InitializeComponent();
        CommandsText.Text = string.Join("\n\n", plans.Select(plan => $"{plan.RelativePath}\n{plan.Description}\nOutput: {plan.OutputPath}\n{plan.Command}"));
        StartButton.Visibility = canStart ? Visibility.Visible : Visibility.Collapsed;
        PreviewDescription.Text = canStart ? "Review the files and output paths. Start conversion creates new copies; originals stay unchanged." : "Preview only. No commands run from this window.";
    }
    private void Start_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

public sealed class ConversionPlanItem { public string RelativePath { get; set; } = ""; public string Description { get; set; } = ""; public string OutputPath { get; set; } = ""; public string Command { get; set; } = ""; }
