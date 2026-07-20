using System.Security.Cryptography;

namespace FixMyVid.LocalEngine;

public sealed class EngineOptions
{
    public int Port { get; }
    public string AccessToken { get; }
    public string PairingCode { get; }
    public string? FfprobePath { get; private set; }
    public string? FfmpegPath { get; private set; }

    private EngineOptions(int port, string accessToken, string pairingCode, string? ffprobePath, string? ffmpegPath)
    {
        Port = port;
        AccessToken = accessToken;
        PairingCode = pairingCode;
        FfprobePath = ffprobePath;
        FfmpegPath = ffmpegPath;
    }
    public static EngineOptions Parse(string[] args)
    {
        var port = 34873;
        string? token = null;
        string? pairingCode = null;
        string? ffprobePath = Environment.GetEnvironmentVariable("FIXMYVID_FFPROBE_PATH");
        string? ffmpegPath = Environment.GetEnvironmentVariable("FIXMYVID_FFMPEG_PATH");
        for (var index = 0; index < args.Length; index++)
        {
            if (args[index].Equals("--port", StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length && int.TryParse(args[++index], out var parsedPort) && parsedPort is > 1024 and < 65536)
            {
                port = parsedPort;
            }
            else if (args[index].Equals("--access-token", StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
            {
                token = args[++index];
            }
            else if (args[index].Equals("--ffprobe", StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
            {
                ffprobePath = args[++index];
            }
            else if (args[index].Equals("--ffmpeg", StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
            {
                ffmpegPath = args[++index];
            }
            else if (args[index].Equals("--pairing-code", StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
            {
                pairingCode = args[++index];
            }
        }

        if (string.IsNullOrWhiteSpace(ffprobePath))
        {
            ffprobePath = FindBundledTool("ffprobe.exe");
        }
        if (string.IsNullOrWhiteSpace(ffprobePath)) ffprobePath = FindWingetFfprobe();
        if (string.IsNullOrWhiteSpace(ffmpegPath)) ffmpegPath = FindBundledTool("ffmpeg.exe") ?? FindWingetTool("ffmpeg.exe");
        pairingCode = string.IsNullOrWhiteSpace(pairingCode) ? RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6") : pairingCode.Trim();
        return new EngineOptions(port, string.IsNullOrWhiteSpace(token) ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) : token, pairingCode, ffprobePath, ffmpegPath);
    }

    public void UpdateToolPaths(string? ffprobePath, string? ffmpegPath)
    {
        if (!string.IsNullOrWhiteSpace(ffprobePath)) FfprobePath = ffprobePath.Trim();
        if (!string.IsNullOrWhiteSpace(ffmpegPath)) FfmpegPath = ffmpegPath.Trim();
    }

    private static string? FindBundledTool(string executable)
    {
        var toolPath = Path.Combine(AppContext.BaseDirectory, "tools", executable);
        return File.Exists(toolPath) ? toolPath : null;
    }

    private static string? FindWingetFfprobe() => FindWingetTool("ffprobe.exe");

    private static string? FindWingetTool(string executable)
    {
        try
        {
            var packagesFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
            if (!Directory.Exists(packagesFolder)) return null;
            foreach (var packageFolder in Directory.EnumerateDirectories(packagesFolder).Where(path => Path.GetFileName(path).Contains("FFmpeg", StringComparison.OrdinalIgnoreCase)))
            {
                var toolPath = Directory.EnumerateFiles(packageFolder, executable, SearchOption.AllDirectories).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(toolPath)) return toolPath;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }
}
