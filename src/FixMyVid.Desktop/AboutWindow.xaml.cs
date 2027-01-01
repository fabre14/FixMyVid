using System.Windows;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace FixMyVid.Next;

public partial class MainWindow
{
    internal bool SettingsVisible;
    internal bool UpdateReady => (!_busy || SettingsVisible) && !HasInlineTool && _queue?.HasActive != true &&
        _queue?.Snapshot.Jobs.Any(j => j.State is JobState.Pending or JobState.Running) != true;
    void Updates_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
}
public partial class AboutWindow : Window
{
    readonly CancellationTokenSource stop = new();
    readonly string history;
    DesktopUpdate? release;
    public AboutWindow()
    {
        InitializeComponent();
        VersionText.Text = $"Installed · {AppInfo.Version}   /   Windows x64";
        using var reader = new StreamReader(typeof(AppInfo).Assembly.GetManifestResourceStream("FixMyVid.Changelog")!);
        History.Text = history = Regex.Replace(reader.ReadToEnd(), @"(?m)^#{1,4} +", "").Replace("**", "");
        Closed += (_, _) => stop.Cancel();
    }
    async void Check_Click(object sender, RoutedEventArgs e)
    {
        CheckButton.IsEnabled = false; Install.Visibility = Visibility.Collapsed; Status.Text = "Checking GitHub…";
        try
        {
            release = await DesktopUpdate.Check(stop.Token);
            bool newer = release.IsNewer(AppInfo.Version);
            Install.Visibility = newer ? Visibility.Visible : Visibility.Collapsed;
            History.Text = newer ? release.Notes + "\n\n" + history : history;
            History.ScrollToHome();
            Status.Text = newer ? $"Version {release.Version} available · {release.Size / 1048576d:0.#} MB. {(DesktopUpdate.Signer.Length == 0 ? "Publisher verification unavailable." : "Windows signature required.")}" : $"Latest stable · {release.Version}. No newer stable update.";
        }
        catch (Exception ex) { Status.Text = "Update check failed. " + ex.Message; }
        finally { CheckButton.IsEnabled = true; }
    }
    async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (release is not { } update || !update.IsNewer(AppInfo.Version)) return;
        if (Application.Current.MainWindow is not MainWindow main || !main.UpdateReady) { Status.Text = "Finish active and pending jobs and close editors first."; return; }
        Install.IsEnabled = CheckButton.IsEnabled = false;
        string? path = null;
        try
        {
            path = await update.Download(new Progress<int>(p => Status.Text = $"Downloading · {p}%"), stop.Token);
            stop.Token.ThrowIfCancellationRequested();
            using var file = File.OpenRead(path);
            await update.Verify(file, stop.Token);
            var verification = "SHA-256 matches GitHub. Publisher identity has not been checked.";
            if (DesktopUpdate.Signer.Length != 0)
            {
                Status.Text = "Checking Windows signature…";
                await update.VerifyPublisher(path, DesktopUpdate.Signer, stop.Token);
                verification = "SHA-256 and Windows publisher verified.";
            }
            stop.Token.ThrowIfCancellationRequested();
            Status.Text = verification;
            if (MessageBox.Show(this, $"Close Fix My Vid and open the Windows installer for {update.Version}?\n\n{verification} A development build will stay in its original folder.", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            stop.Token.ThrowIfCancellationRequested();
            if (!main.UpdateReady) throw new InvalidOperationException("The queue changed. Finish jobs before updating.");
            if (Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }) == null) throw new IOException("Installer did not start.");
            path = null;
            var settings = Owner as SettingsWindow;
            Close();
            settings?.Close();
            _ = main.Dispatcher.BeginInvoke(main.Close);
        }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally
        {
            Install.IsEnabled = CheckButton.IsEnabled = true;
            if (path != null) DesktopUpdate.Discard(path);
        }
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}