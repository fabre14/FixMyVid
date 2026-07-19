using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace FixMyVid.LocalLauncher;

public partial class MainWindow : Window
{
    private const int EnginePort = 34873;
    private readonly string _accessToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly string _pairingCode = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
    private readonly HttpClient _http = new() { BaseAddress = new Uri($"http://127.0.0.1:{EnginePort}") };
    private Process? _engine;

    public MainWindow()
    {
        InitializeComponent();
        PairingCodeText.Text = _pairingCode;
        Loaded += async (_, _) => await StartEngineAsync();
    }

    private async Task StartEngineAsync()
    {
        var engineDll = Path.Combine(AppContext.BaseDirectory, "LocalEngine", "FixMyVid.LocalEngine.dll");
        if (!File.Exists(engineDll)) { StatusText.Text = "Local engine files are missing. Rebuild or reinstall Fix My Vid Local."; return; }
        try
        {
            var startInfo = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
            startInfo.ArgumentList.Add(engineDll); startInfo.ArgumentList.Add("--port"); startInfo.ArgumentList.Add(EnginePort.ToString());
            startInfo.ArgumentList.Add("--access-token"); startInfo.ArgumentList.Add(_accessToken); startInfo.ArgumentList.Add("--pairing-code"); startInfo.ArgumentList.Add(_pairingCode);
            var bundledFfprobe = Path.Combine(AppContext.BaseDirectory, "LocalEngine", "tools", "ffprobe.exe");
            if (File.Exists(bundledFfprobe)) { startInfo.ArgumentList.Add("--ffprobe"); startInfo.ArgumentList.Add(bundledFfprobe); }
            var bundledFfmpeg = Path.Combine(AppContext.BaseDirectory, "LocalEngine", "tools", "ffmpeg.exe");
            if (File.Exists(bundledFfmpeg)) { startInfo.ArgumentList.Add("--ffmpeg"); startInfo.ArgumentList.Add(bundledFfmpeg); }
            _engine = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start Fix My Vid Local Engine.");
            for (var attempt = 0; attempt < 12; attempt++)
            {
                await Task.Delay(350);
                try
                {
                    var health = await _http.GetFromJsonAsync<EngineHealth>("/health");
                    if (health is not null)
                    {
                        StatusText.Text = health.FfprobeReady
                            ? "Dashboard opened. Your media stays on this PC; close this window to end the local session."
                            : "Local engine is running, but FFprobe was not detected. Install FFmpeg or configure FFprobe before analysing media.";
                        OpenDashboard();
                        return;
                    }
                }
                catch { }
            }
            StatusText.Text = "The local engine did not become ready. Confirm that the port is available and the .NET runtime is installed.";
        }
        catch (Exception exception) { StatusText.Text = $"Could not start local engine: {exception.Message}"; }
    }

    private void CopyCode_Click(object sender, RoutedEventArgs e) => Clipboard.SetText(_pairingCode);

    private void OpenDashboard_Click(object sender, RoutedEventArgs e)
    {
        if (_engine is null || _engine.HasExited)
        {
            StatusText.Text = "Start the local engine before opening the dashboard.";
            return;
        }

        OpenDashboard();
        StatusText.Text = "Opened the dashboard locally. Enter the pairing code there once to connect this browser.";
    }

    private static void OpenDashboard() => Process.Start(new ProcessStartInfo($"http://127.0.0.1:{EnginePort}/app/") { UseShellExecute = true });

    private async void GrantFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_engine is null || _engine.HasExited) { StatusText.Text = "Start the local engine before granting a folder."; return; }
        var picker = new OpenFolderDialog { Title = "Grant a media library folder to Fix My Vid Local" };
        if (picker.ShowDialog() != true) return;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/folder-grants") { Content = JsonContent.Create(new { folder = picker.FolderName }) };
            request.Headers.Add("X-FixMyVid-Engine-Token", _accessToken);
            using var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException("The local engine rejected this folder grant.");
            GrantedFolderText.Text = picker.FolderName;
            StatusText.Text = "Folder granted locally. A paired browser can now analyze this library.";
        }
        catch (Exception exception) { StatusText.Text = $"Folder could not be granted: {exception.Message}"; }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Window_Closed(object? sender, EventArgs e)
    {
        _http.Dispose();
        try { if (_engine is { HasExited: false }) _engine.Kill(entireProcessTree: true); }
        catch { }
    }

    private sealed class EngineHealth
    {
        public string Product { get; set; } = "";
        public bool FfprobeReady { get; set; }
    }
}
