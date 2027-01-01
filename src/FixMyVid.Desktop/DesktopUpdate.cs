using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FixMyVid.Next;

internal sealed record DesktopUpdate(string Version, string Url, string Digest, long Size, string Notes)
{
    internal const string Latest = "https://api.github.com/repos/fabre14/FixMyVid/releases/latest";
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10) };
    static DesktopUpdate() { Client.DefaultRequestHeaders.UserAgent.ParseAdd("FixMyVid/" + AppInfo.Version); }
    internal static DesktopUpdate Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        string tag = r.GetProperty("tag_name").GetString() ?? "";
        if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean() || !Regex.IsMatch(tag, @"\Av[0-9]+\.[0-9]+\.[0-9]+\z"))
            throw new InvalidDataException("Expected a stable version.");
        var file = $"FixMyVid-Setup-{tag[1..]}-desktop-framework-dependent.exe";
        var asset = r.GetProperty("assets").EnumerateArray().SingleOrDefault(a => a.GetProperty("name").GetString() == file);
        var url = $"https://github.com/fabre14/FixMyVid/releases/download/{tag}/{file}";
        if (asset.ValueKind != JsonValueKind.Object || asset.GetProperty("browser_download_url").GetString() != url)
            throw new InvalidDataException("No matching official Windows installer.");
        var digest = asset.GetProperty("digest").GetString() ?? "";
        var size = asset.GetProperty("size").GetInt64();
        if (!Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z") || size is <= 0 or > 1073741824)
            throw new InvalidDataException("Installer size or SHA-256 unavailable.");
        return new(tag[1..], url, digest[7..], size, r.GetProperty("body").GetString() ?? "");
    }
    internal bool IsNewer(string current)
    {
        var local = System.Version.Parse(current.Split('-')[0]);
        var remote = System.Version.Parse(Version);
        return remote > local || remote == local && current.Contains('-');
    }
    internal static async Task<DesktopUpdate> Check(CancellationToken token) => Parse(await Client.GetStringAsync(Latest, token));
    internal async Task Verify(Stream file, CancellationToken token)
    {
        file.Position = 0;
        if (file.Length != Size || !Convert.ToHexString(await SHA256.HashDataAsync(file, token)).Equals(Digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Installer verification failed.");
    }
    internal static readonly string Signer = typeof(DesktopUpdate).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "UpdateSignerSha256").Value ?? "";

    internal async Task VerifyPublisher(string path, string fingerprint, CancellationToken token)
    {
        if (!Regex.IsMatch(fingerprint, @"\A[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("Invalid update certificate configuration.");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory
        };
        start.Environment["FMV_SETUP"] = path;
        start.Environment["FMV_CERT"] = fingerprint;
        start.Environment["FMV_VERSION"] = Version + ".0";
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command", """
            $ErrorActionPreference = 'Stop'
            $s = Microsoft.PowerShell.Security\Get-AuthenticodeSignature -LiteralPath $env:FMV_SETUP
            if ($s.Status -ne 'Valid' -or !$s.TimeStamperCertificate) { exit 1 }
            $hash = [Security.Cryptography.SHA256]::Create().ComputeHash($s.SignerCertificate.RawData)
            if ([BitConverter]::ToString($hash).Replace('-','') -ne $env:FMV_CERT) { exit 1 }
            $v = [Diagnostics.FileVersionInfo]::GetVersionInfo($env:FMV_SETUP)
            if ($v.ProductName.Trim() -ne 'Fix My Vid' -or $v.FileVersion.Trim() -ne $env:FMV_VERSION) { exit 1 }
            exit 0
            """ }) start.ArgumentList.Add(arg);
        using var check = Process.Start(start) ?? throw new IOException("Windows verification unavailable.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(1));
        try { await check.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { if (!check.HasExited) check.Kill(); throw; }
        if (check.ExitCode != 0) throw new InvalidDataException("Installer publisher or version could not be verified.");
    }

    internal static void Discard(string path)
    {
        try { File.Delete(path); Directory.Delete(Path.GetDirectoryName(path)!); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal async Task<string> Download(IProgress<int> progress, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        token = timeout.Token;
        var path = Path.Combine(Directory.CreateTempSubdirectory("FixMyVid-update-").FullName, Path.GetFileName(Url));
        try
        {
            using var response = await Client.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync(token);
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true);
            var buffer = new byte[81920];
            int last = -1;
            while (await input.ReadAsync(buffer, token) is int n && n > 0)
            {
                if (file.Position + n > Size) throw new InvalidDataException("Unexpected installer size.");
                await file.WriteAsync(buffer.AsMemory(0, n), token);
                int percent = (int)(100 * file.Position / Size);
                if (last != percent) progress.Report(last = percent);
            }
            await Verify(file, token);
            return path;
        }
        catch { Discard(path); throw; }
    }
}