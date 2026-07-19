using System.Windows;

namespace FixMyVid.Next;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        VersionText.Text = $"Version {AppInfo.Version}";
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
