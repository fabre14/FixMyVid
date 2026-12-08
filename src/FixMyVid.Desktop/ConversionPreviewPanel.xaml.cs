using System.Windows;

namespace FixMyVid.Next;

public partial class ConversionPreviewPanel : StudioToolPanel
{
    public ConversionPreviewPanel(IEnumerable<ConversionPlanItem> plans)
    {
        InitializeComponent();
        CommandsText.Text = string.Join("\n\n", plans.Select(plan => $"{plan.RelativePath}\n{plan.Description}\nOutput: {plan.OutputPath}\n{plan.Command}"));
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Complete(false);
}

public sealed class ConversionPlanItem { public string RelativePath { get; set; } = ""; public string Description { get; set; } = ""; public string OutputPath { get; set; } = ""; public string Command { get; set; } = ""; }
