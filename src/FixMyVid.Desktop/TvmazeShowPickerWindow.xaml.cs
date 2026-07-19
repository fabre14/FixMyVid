using System.Windows;

namespace FixMyVid.Next;

public partial class TvmazeShowPickerWindow : Window
{
    public TvmazeShow? SelectedShow { get; private set; }
    public TvmazeShowPickerWindow(IEnumerable<TvmazeShow> shows, string provider = "TVmaze") { InitializeComponent(); TitleText.Text = $"Resultados de {provider}"; ShowsGrid.ItemsSource = shows.ToList(); if (ShowsGrid.Items.Count > 0) ShowsGrid.SelectedIndex = 0; }
    private void Choose_Click(object sender, RoutedEventArgs e) { if (ShowsGrid.SelectedItem is not TvmazeShow show) { MessageBox.Show("Selecciona una serie.", "Metadatos", MessageBoxButton.OK, MessageBoxImage.Warning); return; } SelectedShow = show; DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed class TvmazeShow { public string Id { get; set; } = ""; public string Name { get; set; } = ""; public string Year { get; set; } = ""; public string Country { get; set; } = ""; public string Provider { get; set; } = ""; }
