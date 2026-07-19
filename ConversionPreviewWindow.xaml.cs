using System.Windows;

namespace FixMyVid.Next;

public partial class ConversionPreviewWindow : Window
{
    public ConversionPreviewWindow(IEnumerable<ConversionPlanItem> plans) { InitializeComponent(); CommandsText.Text = string.Join("\n\n", plans.Select(plan => $"{plan.RelativePath}\nDestino: {plan.OutputPath}\n{plan.Command}")); }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

public sealed class ConversionPlanItem { public string RelativePath { get; set; } = ""; public string OutputPath { get; set; } = ""; public string Command { get; set; } = ""; }
