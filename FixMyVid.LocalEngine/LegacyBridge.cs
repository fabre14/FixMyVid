using System.Diagnostics;
using System.Text.Json;

namespace FixMyVid.LocalEngine;

public sealed class LegacyBridge
{
    private readonly ILogger<LegacyBridge> _logger;
    private readonly EngineOptions _options;

    public LegacyBridge(ILogger<LegacyBridge> logger, EngineOptions options) { _logger = logger; _options = options; }

    public async Task<JsonElement> AnalyzeAsync(AnalyzeRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Folder) || !Directory.Exists(request.Folder))
        {
            throw new InvalidOperationException("The requested analysis folder does not exist.");
        }

        var scriptPath = Path.Combine(AppContext.BaseDirectory, "FixMyVid.Legacy", "analizar_pelis_mejorado.ps1");
        if (!File.Exists(scriptPath))
        {
            throw new FileNotFoundException("The bundled Fix My Vid analysis engine was not found.", scriptPath);
        }

        var startInfo = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(scriptPath);
        startInfo.ArgumentList.Add("-BridgeAnalyze");
        startInfo.ArgumentList.Add("-Carpeta");
        startInfo.ArgumentList.Add(Path.GetFullPath(request.Folder));
        startInfo.ArgumentList.Add("-TVProfileId");
        startInfo.ArgumentList.Add(string.IsNullOrWhiteSpace(request.ProfileId) ? "samsung_tizen_qled" : request.ProfileId);
        if (!string.IsNullOrWhiteSpace(_options.FfprobePath))
        {
            startInfo.ArgumentList.Add("-FfprobePath");
            startInfo.ArgumentList.Add(_options.FfprobePath);
        }
        if (!request.IncludeSubfolders) startInfo.ArgumentList.Add("-NoSubfolders");

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the local analysis engine.");
        using var cancellationRegistration = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch { /* Process may have exited between the check and kill. */ }
        });
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var output = await outputTask;
        var errors = await errorTask;
        if (string.IsNullOrWhiteSpace(output))
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(errors) ? "The local analysis engine returned no response." : errors.Trim());
        }

        using var document = JsonDocument.Parse(output);
        if (document.RootElement.TryGetProperty("Error", out var error) && error.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(error.GetString()))
        {
            throw new InvalidOperationException(error.GetString());
        }
        _logger.LogInformation("Local analysis completed for {Folder}", request.Folder);
        return document.RootElement.Clone();
    }
}
