using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace FixMyVid.Next;

/// <summary>Typed, UTF-8 requests over stdin; no filenames or credentials become PowerShell source.</summary>
public static class MediaBridge
{
    public static ProcessStartInfo CreateRequest(string script, string bridgeCommand, string folder, string profileId, bool includeSubfolders)
    {
        var startInfo = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        startInfo.ArgumentList.Add("-NoProfile"); startInfo.ArgumentList.Add("-ExecutionPolicy"); startInfo.ArgumentList.Add("Bypass"); startInfo.ArgumentList.Add("-File"); startInfo.ArgumentList.Add(script); startInfo.ArgumentList.Add(bridgeCommand); startInfo.ArgumentList.Add("-Carpeta"); startInfo.ArgumentList.Add(folder); startInfo.ArgumentList.Add("-TVProfileId"); startInfo.ArgumentList.Add(profileId);
        if (!includeSubfolders) startInfo.ArgumentList.Add("-NoSubfolders");
        return startInfo;
    }

    public static void AddPositions(ProcessStartInfo startInfo, string name, IEnumerable<int> positions)
    {
        var values = positions.ToList(); if (values.Count == 0) return;
        startInfo.ArgumentList.Add(name); foreach (var value in values) startInfo.ArgumentList.Add(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }


    private const string Bootstrap = """
        $ErrorActionPreference = 'Stop'
        [Console]::InputEncoding = New-Object Text.UTF8Encoding($false)
        [Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
        try {
            $request = [Console]::In.ReadToEnd() | ConvertFrom-Json
            $metadata = (Get-Command -Name $request.Script).Parameters
            $parameters = @{}
            $arguments = @($request.Arguments)
            for ($i = 0; $i -lt $arguments.Count; $i++) {
                $name = $arguments[$i].TrimStart('-')
                if (-not $metadata.ContainsKey($name)) { throw "Unknown media parameter: $name" }
                $type = $metadata[$name].ParameterType
                if ($type -eq [Management.Automation.SwitchParameter]) { $parameters[$name] = $true; continue }
                $values = New-Object Collections.Generic.List[string]
                while ($i + 1 -lt $arguments.Count) {
                    $next = [string]$arguments[$i + 1]
                    if ($next.StartsWith('-') -and $metadata.ContainsKey($next.TrimStart('-'))) { break }
                    $i++; $values.Add($next)
                    if (-not $type.IsArray) { break }
                }
                if ($type -eq [bool]) {
                    $parameters[$name] = [bool]::Parse($values[0].TrimStart('$'))
                } elseif ($type.IsArray) {
                    $parameters[$name] = [Management.Automation.LanguagePrimitives]::ConvertTo($values.ToArray(), $type)
                } else {
                    if ($values.Count -ne 1) { throw "Missing value for $name" }
                    $parameters[$name] = [Management.Automation.LanguagePrimitives]::ConvertTo($values[0], $type)
                }
            }
            if ($parameters.BridgeAnalyze -and $null -ne $request.Probes) {
                $parameters.BridgeProbeCache = @($request.Probes)
            }
            & $request.Script @parameters
        } catch {
            [Console]::Out.WriteLine((@{ Error = $_.Exception.Message } | ConvertTo-Json -Compress))
            exit 1
        }
        """;

    private static readonly JsonSerializerOptions ResponseOptions = new() { PropertyNameCaseInsensitive = true };

    internal static async Task<RestorationEngine> OpenEngineAsync(string script, string folder, string profile, bool recursive)
    {
        var request = CreateRequest(script, "-BridgeGetSettings", folder, profile, recursive);
        var settings = await RunAsync<SettingsBridgeResponse>(request).ConfigureAwait(false);
        if (!StudioWorkspace.HasFfmpeg(settings)) throw new InvalidOperationException("Set working FFmpeg and FFprobe paths in Settings.");
        return new RestorationEngine(settings.FfmpegDetected, settings.FfprobeDetected);
    }

    public static Task<T> RunAsync<T>(ProcessStartInfo request) where T : class => RunAsync<T>(request, null);

    // Keep encoding and parsing large library responses off the WPF dispatcher.
    internal static Task<T> RunAsync<T>(ProcessStartInfo request, ProbeEntry[]? probes) where T : class =>
        Task.Run(() => ExecuteAsync<T>(request, probes));

    private static async Task<T> ExecuteAsync<T>(ProcessStartInfo request, ProbeEntry[]? probes) where T : class
    {
        var fileIndex = request.ArgumentList.IndexOf("-File");
        if (fileIndex < 0 || fileIndex + 1 >= request.ArgumentList.Count)
            throw new InvalidOperationException("The media engine request has no script.");
        var payload = JsonSerializer.Serialize(new
        {
            Probes = probes,
            Script = request.ArgumentList[fileIndex + 1],
            Arguments = request.ArgumentList.Skip(fileIndex + 2).ToArray()
        });
        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(Bootstrap)) })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("The media engine could not start.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorsTask = process.StandardError.ReadToEndAsync();
        try
        {
            await process.StandardInput.WriteAsync(payload);
            process.StandardInput.Close();
            await process.WaitForExitAsync();
            var output = await outputTask;
            var errors = await errorsTask;
            if (string.IsNullOrWhiteSpace(output))
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(errors) ? "The media engine returned no results." : errors.Trim());
            using var document = JsonDocument.Parse(output);
            if (document.RootElement.TryGetProperty("Error", out var error) && !string.IsNullOrWhiteSpace(error.GetString()))
                throw new InvalidOperationException(error.GetString());
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"The media engine stopped (code {process.ExitCode}). {errors.Trim()}");
            return document.RootElement.Deserialize<T>(ResponseOptions)
                ?? throw new InvalidOperationException("The media engine returned an empty response.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("The media engine returned an unreadable response. Check the file and configured FFmpeg tools.", ex);
        }
        finally
        {
            if (!process.HasExited) { try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } }
        }
    }

    internal static void TryCleanStaging(DirectoryInfo staging)
    {
        // A locked temporary file must not turn a published result into a failed job.
        try
        {
            foreach (var file in staging.EnumerateFiles()) TryDelete(file.FullName);
            staging.Delete();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
