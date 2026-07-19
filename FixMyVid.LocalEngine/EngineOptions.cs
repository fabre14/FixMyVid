using System.Security.Cryptography;

namespace FixMyVid.LocalEngine;

public sealed record EngineOptions(int Port, string AccessToken, string PairingCode, string? FfprobePath)
{
    public static EngineOptions Parse(string[] args)
    {
        var port = 34873;
        string? token = null;
        string? pairingCode = null;
        string? ffprobePath = Environment.GetEnvironmentVariable("FIXMYVID_FFPROBE_PATH");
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
            else if (args[index].Equals("--pairing-code", StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
            {
                pairingCode = args[++index];
            }
        }

        if (string.IsNullOrWhiteSpace(ffprobePath))
        {
            var bundledFfprobe = Path.Combine(AppContext.BaseDirectory, "tools", "ffprobe.exe");
            if (File.Exists(bundledFfprobe)) ffprobePath = bundledFfprobe;
        }
        if (string.IsNullOrWhiteSpace(ffprobePath)) ffprobePath = FindWingetFfprobe();
        pairingCode = string.IsNullOrWhiteSpace(pairingCode) ? RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6") : pairingCode.Trim();
        return new EngineOptions(port, string.IsNullOrWhiteSpace(token) ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) : token, pairingCode, ffprobePath);
    }

    private static string? FindWingetFfprobe()
    {
        try
        {
            var packagesFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
            if (!Directory.Exists(packagesFolder)) return null;
            foreach (var packageFolder in Directory.EnumerateDirectories(packagesFolder).Where(path => Path.GetFileName(path).Contains("FFmpeg", StringComparison.OrdinalIgnoreCase)))
            {
                var ffprobe = Directory.EnumerateFiles(packageFolder, "ffprobe.exe", SearchOption.AllDirectories).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(ffprobe)) return ffprobe;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }
}
