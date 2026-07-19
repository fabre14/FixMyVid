using System.Windows;

namespace FixMyVid.Next;

public partial class ManualRenameWindow : Window
{
    public ManualRenameOptions? Options { get; private set; }
    public ManualRenameWindow(string suggestedSeriesName) { InitializeComponent(); SeriesNameText.Text = suggestedSeriesName; }
    private void Preview_Click(object sender, RoutedEventArgs e) => Choose(RenameMode.Manual);
    private void Provider_Click(object sender, RoutedEventArgs e) => Choose(RenameMode.Online);
    private void Choose(RenameMode mode) { var name = SeriesNameText.Text.Trim(); if (string.IsNullOrWhiteSpace(name)) { MessageBox.Show("Introduce el nombre de la serie.", "Renombrar episodios", MessageBoxButton.OK, MessageBoxImage.Warning); return; } var format = (FormatCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "NumberAndFileTitle"; var provider = (ProviderCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "TVmaze"; Options = new ManualRenameOptions(name, format, mode, provider); DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed record ManualRenameOptions(string SeriesName, string Format, RenameMode Mode, string Provider);
public enum RenameMode { Manual, Online }
