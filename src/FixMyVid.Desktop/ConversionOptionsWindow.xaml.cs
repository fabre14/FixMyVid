using System.Windows;

namespace FixMyVid.Next;

public partial class ConversionOptionsWindow : Window
{
    public string? ConversionType { get; private set; }
    public bool PreviewOnly { get; private set; }
    public ConversionOptionsWindow() => InitializeComponent();
    private void Continue_Click(object sender, RoutedEventArgs e) { ConversionType = (ActionCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString(); DialogResult = true; }
    private void Preview_Click(object sender, RoutedEventArgs e) { ConversionType = (ActionCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString(); PreviewOnly = true; DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
