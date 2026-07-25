using System.Diagnostics;
using System.Buffers;
using System.Text.Json;

namespace FixMyVid.LocalEngine;

public sealed class LegacyBridge
{
    private readonly ILogger<LegacyBridge> _logger;
    private readonly EngineOptions _options;

    public LegacyBridge(ILogger<LegacyBridge> logger, EngineOptions options) { _logger = logger; _options = options; }

    public async Task<JsonElement> AnalyzeAsync(AnalyzeRequest request, Action<ConversionProgress> reportProgress, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Folder) || !Directory.Exists(request.Folder))
        {
            throw new InvalidOperationException("The requested analysis folder does not exist.");
        }

        var progressPath = Path.Combine(Path.GetTempPath(), $"fixmyvid-analysis-progress-{Guid.NewGuid():N}.json");
        var cancelPath = Path.Combine(Path.GetTempPath(), $"fixmyvid-analysis-cancel-{Guid.NewGuid():N}.signal");
        try
        {
            var arguments = new List<string> { "-BridgeAnalyze", "-Carpeta", Path.GetFullPath(request.Folder), "-TVProfileId", string.IsNullOrWhiteSpace(request.ProfileId) ? "samsung_tizen_qled" : request.ProfileId, "-BridgeProgressPath", progressPath, "-BridgeCancelSignalPath", cancelPath };
            if (!request.IncludeSubfolders) arguments.Add("-NoSubfolders");
            var result = await RunBridgeAsync(arguments, cancellationToken, () => ReadProgress(progressPath, reportProgress), () => File.WriteAllText(cancelPath, "cancel"));
            _logger.LogInformation("Local analysis completed for {Folder}", request.Folder);
            return result;
        }
        finally
        {
            TryDelete(progressPath); TryDelete(cancelPath);
        }
    }

    public Task<JsonElement> PreviewConversionsAsync(ConversionRequest request, CancellationToken cancellationToken)
    {
        var arguments = BuildConversionArguments("-BridgePreviewConvert", request);
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> InspectTracksAsync(TrackInspectRequest request, CancellationToken cancellationToken) => RunBridgeAsync(BuildSelectionArguments("-BridgeInspectTracks", request.Folder, request.FilePaths, request.ProfileId), cancellationToken);

    public Task<JsonElement> ApplyTracksAsync(TrackApplyRequest request, CancellationToken cancellationToken)
    {
        var arguments = BuildSelectionArguments("-BridgeApplyTracks", request.Folder, request.FilePaths, request.ProfileId);
        AddPositions(arguments, "-BridgeVideoPosition", request.VideoPositions);
        AddPositions(arguments, "-BridgeAudioPosition", request.AudioPositions);
        AddPositions(arguments, "-BridgeSubtitlePosition", request.SubtitlePositions);
        if (request.ConvertAudio) arguments.Add("-BridgeConvertAudio");
        if (request.ConvertVideo) arguments.Add("-BridgeConvertVideo");
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> ApplyLanguageProfileAsync(LanguageProfileRequest request, CancellationToken cancellationToken)
    {
        var arguments = BuildSelectionArguments("-BridgeApplyLanguageProfile", request.Folder, request.FilePaths, request.ProfileId);
        AddStrings(arguments, "-BridgeAudioLanguage", request.AudioLanguages);
        AddStrings(arguments, "-BridgeProfileSubtitleLanguage", request.SubtitleLanguages);
        if (request.KeepOtherAudio) arguments.Add("-BridgeKeepOtherAudio");
        if (request.KeepBestAudio) arguments.Add("-BridgeKeepBestAudio");
        if (request.RemoveAllSubtitles) arguments.Add("-BridgeRemoveAllSubtitles");
        if (request.KeepAllSubtitles) arguments.Add("-BridgeKeepAllSubtitles");
        if (request.KeepOtherSubtitles) arguments.Add("-BridgeKeepOtherSubtitles");
        if (request.ConvertAudio) arguments.Add("-BridgeConvertAudio");
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> EmbedSrtAsync(SubtitleEmbedRequest request, string srtPath, CancellationToken cancellationToken)
    {
        var arguments = BuildSelectionArguments("-BridgeEmbedSrt", request.Folder, request.FilePaths, request.ProfileId);
        arguments.Add("-BridgeSrtPath"); arguments.Add(srtPath); arguments.Add("-BridgeSubtitleLanguage"); arguments.Add(request.Language);
        if (request.ReplaceAllSubtitles) arguments.Add("-BridgeReplaceAllSubtitles");
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> MatchSrtBatchAsync(SubtitleBatchRequest request, string srtFolder, CancellationToken cancellationToken)
    {
        var arguments = BuildSelectionArguments("-BridgeMatchSrtBatch", request.Folder, request.FilePaths, request.ProfileId);
        arguments.Add("-BridgeSrtFolder"); arguments.Add(srtFolder);
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> EmbedSrtBatchAsync(SubtitleBatchRequest request, string srtFolder, CancellationToken cancellationToken)
    {
        var arguments = BuildSelectionArguments("-BridgeEmbedSrtBatch", request.Folder, request.FilePaths, request.ProfileId);
        arguments.Add("-BridgeSrtFolder"); arguments.Add(srtFolder); arguments.Add("-BridgeSubtitleLanguage"); arguments.Add(request.Language);
        if (request.ReplaceAllSubtitles) arguments.Add("-BridgeReplaceAllSubtitles");
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> ExtractSubtitlesAsync(SubtitleExtractRequest request, CancellationToken cancellationToken)
    {
        var arguments = BuildSelectionArguments("-BridgeExtractSubtitles", request.Folder, request.FilePaths, request.ProfileId);
        AddPositions(arguments, "-BridgeSubtitlePosition", request.SubtitlePositions);
        if (request.ConvertToSrt) arguments.Add("-BridgeConvertSubtitlesToSrt");
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> PreviewManualRenameAsync(ManualRenameRequest request, CancellationToken cancellationToken) => RunBridgeAsync(BuildRenameArguments("-BridgePreviewManualRename", request), cancellationToken);
    public Task<JsonElement> ApplyManualRenameAsync(ManualRenameRequest request, CancellationToken cancellationToken) => RunBridgeAsync(BuildRenameArguments("-BridgeApplyManualRename", request), cancellationToken);

    public Task<JsonElement> SearchOnlineSeriesAsync(SeriesSearchRequest request, CancellationToken cancellationToken)
    {
        var arguments = new List<string> { "-BridgeSearchOnlineSeries", "-BridgeRenameProvider", request.Provider, "-BridgeSeriesName", request.SeriesName };
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> PreviewOnlineRenameAsync(OnlineRenameRequest request, CancellationToken cancellationToken) => RunBridgeAsync(BuildOnlineRenameArguments("-BridgePreviewOnlineRename", request), cancellationToken);
    public Task<JsonElement> ApplyOnlineRenameAsync(OnlineRenameRequest request, CancellationToken cancellationToken) => RunBridgeAsync(BuildOnlineRenameArguments("-BridgeApplyOnlineRename", request), cancellationToken);

    public Task<JsonElement> GetSettingsAsync(CancellationToken cancellationToken) => RunBridgeAsync(["-BridgeGetSettings"], cancellationToken);

    public Task<JsonElement> SaveSettingsAsync(SettingsRequest request, CancellationToken cancellationToken)
    {
        var arguments = new List<string> { "-BridgeSaveSettings" };
        if (!string.IsNullOrWhiteSpace(request.FfmpegPath)) { arguments.Add("-BridgeFfmpegPath"); arguments.Add(request.FfmpegPath); }
        if (!string.IsNullOrWhiteSpace(request.FfprobePath)) { arguments.Add("-BridgeFfprobePath"); arguments.Add(request.FfprobePath); }
        if (request.PostConversionValidation.HasValue) { arguments.Add("-BridgeSetPostConversionValidation"); arguments.Add("-BridgePostConversionValidation"); arguments.Add(request.PostConversionValidation.Value ? "$true" : "$false"); }
        if (request.ClearOpenSubtitlesApiKey) arguments.Add("-BridgeClearOpenSubtitlesApiKey");
        else if (!string.IsNullOrWhiteSpace(request.OpenSubtitlesApiKey)) { arguments.Add("-BridgeSetOpenSubtitlesApiKey"); arguments.Add("-BridgeOpenSubtitlesApiKey"); arguments.Add(request.OpenSubtitlesApiKey); }
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> SearchOpenSubtitlesAsync(OpenSubtitlesSearchRequest request, CancellationToken cancellationToken)
    {
        var arguments = BuildSelectionArguments("-BridgeSearchOpenSubtitles", request.Folder, [request.FilePath], "samsung_tizen_qled");
        arguments.Add("-BridgeSearchLanguage"); arguments.Add(request.Language);
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public Task<JsonElement> DownloadOpenSubtitleAsync(OpenSubtitlesDownloadRequest request, CancellationToken cancellationToken)
    {
        var arguments = BuildSelectionArguments("-BridgeDownloadOpenSubtitle", request.Folder, [request.FilePath], "samsung_tizen_qled");
        arguments.Add("-BridgeSearchLanguage"); arguments.Add(request.Language); arguments.Add("-BridgeSubtitleFileId"); arguments.Add(request.FileId.ToString());
        if (request.Forced) arguments.Add("-BridgeSubtitleForced");
        if (request.HearingImpaired) arguments.Add("-BridgeSubtitleHearingImpaired");
        return RunBridgeAsync(arguments, cancellationToken);
    }

    public async Task<JsonElement> ConvertAsync(ConversionRequest request, Action<ConversionProgress> reportProgress, CancellationToken cancellationToken)
    {
        var progressPath = Path.Combine(Path.GetTempPath(), $"fixmyvid-progress-{Guid.NewGuid():N}.json");
        var cancelPath = Path.Combine(Path.GetTempPath(), $"fixmyvid-cancel-{Guid.NewGuid():N}.signal");
        try
        {
            var arguments = BuildConversionArguments("-BridgeConvert", request);
            arguments.Add("-BridgeProgressPath"); arguments.Add(progressPath);
            arguments.Add("-BridgeCancelSignalPath"); arguments.Add(cancelPath);
            return await RunBridgeAsync(arguments, cancellationToken, () => ReadProgress(progressPath, reportProgress), () => File.WriteAllText(cancelPath, "cancel"));
        }
        finally
        {
            TryDelete(progressPath); TryDelete(cancelPath);
        }
    }

    public async Task<JsonElement> RecoverIncompleteAsync(RecoveryRequest request, Action<ConversionProgress> reportProgress, CancellationToken cancellationToken)
    {
        var progressPath = Path.Combine(Path.GetTempPath(), $"fixmyvid-recovery-progress-{Guid.NewGuid():N}.json");
        var cancelPath = Path.Combine(Path.GetTempPath(), $"fixmyvid-recovery-cancel-{Guid.NewGuid():N}.signal");
        try
        {
            var arguments = new List<string> { "-BridgeRecoverIncomplete", "-Carpeta", Path.GetFullPath(request.Folder), "-BridgeFilePath" };
            arguments.AddRange(request.FilePaths.Select(Path.GetFullPath));
            arguments.Add("-BridgeProgressPath"); arguments.Add(progressPath);
            arguments.Add("-BridgeCancelSignalPath"); arguments.Add(cancelPath);
            return await RunBridgeAsync(arguments, cancellationToken, () => ReadProgress(progressPath, reportProgress), () => File.WriteAllText(cancelPath, "cancel"));
        }
        finally
        {
            TryDelete(progressPath); TryDelete(cancelPath);
        }
    }

    private List<string> BuildConversionArguments(string mode, ConversionRequest request)
    {
        var arguments = new List<string> { mode, "-Carpeta", Path.GetFullPath(request.Folder), "-TVProfileId", string.IsNullOrWhiteSpace(request.ProfileId) ? "samsung_tizen_qled" : request.ProfileId, "-BridgeFilePath" };
        arguments.AddRange(request.FilePaths.Select(Path.GetFullPath));
        if (!string.IsNullOrWhiteSpace(request.ConversionType)) { arguments.Add("-BridgeConversionType"); arguments.Add(request.ConversionType); }
        var resourceMode = request.ResourceMode?.Trim().ToLowerInvariant();
        if (resourceMode is "low" or "balanced" or "fast") { arguments.Add("-BridgeResourceMode"); arguments.Add(resourceMode); }
        return arguments;
    }

    private static List<string> BuildSelectionArguments(string mode, string folder, IEnumerable<string> filePaths, string? profileId)
    {
        var arguments = new List<string> { mode, "-Carpeta", Path.GetFullPath(folder), "-TVProfileId", string.IsNullOrWhiteSpace(profileId) ? "samsung_tizen_qled" : profileId, "-BridgeFilePath" };
        arguments.AddRange(filePaths.Select(Path.GetFullPath));
        return arguments;
    }

    private static void AddPositions(List<string> arguments, string parameter, IEnumerable<int> positions)
    {
        var values = positions.Distinct().Where(position => position >= 0).ToArray();
        if (values.Length == 0) return;
        arguments.Add(parameter); arguments.AddRange(values.Select(value => value.ToString()));
    }

    private static void AddStrings(List<string> arguments, string parameter, IEnumerable<string> values)
    {
        var nonEmpty = values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (nonEmpty.Length == 0) return;
        arguments.Add(parameter); arguments.AddRange(nonEmpty);
    }

    private static List<string> BuildRenameArguments(string mode, ManualRenameRequest request)
    {
        var arguments = BuildSelectionArguments(mode, request.Folder, request.FilePaths, "samsung_tizen_qled");
        arguments.Add("-BridgeSeriesName"); arguments.Add(request.SeriesName); arguments.Add("-BridgeRenameFormat"); arguments.Add(request.RenameFormat);
        return arguments;
    }

    private static List<string> BuildOnlineRenameArguments(string mode, OnlineRenameRequest request)
    {
        var arguments = BuildSelectionArguments(mode, request.Folder, request.FilePaths, "samsung_tizen_qled");
        arguments.Add("-BridgeSeriesName"); arguments.Add(request.SeriesName); arguments.Add("-BridgeRenameProvider"); arguments.Add(request.Provider); arguments.Add("-BridgeProviderShowId"); arguments.Add(request.ProviderShowId);
        return arguments;
    }

    private async Task<JsonElement> RunBridgeAsync(IReadOnlyList<string> bridgeArguments, CancellationToken cancellationToken, Action? onPolling = null, Action? onCancellation = null)
    {
        var scriptPath = Path.Combine(AppContext.BaseDirectory, "FixMyVid.Legacy", "analizar_pelis_mejorado.ps1");
        if (!File.Exists(scriptPath)) throw new FileNotFoundException("The bundled Fix My Vid analysis engine was not found.", scriptPath);
        var startInfo = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        startInfo.ArgumentList.Add("-NoProfile"); startInfo.ArgumentList.Add("-ExecutionPolicy"); startInfo.ArgumentList.Add("Bypass"); startInfo.ArgumentList.Add("-File"); startInfo.ArgumentList.Add(scriptPath);
        foreach (var argument in bridgeArguments) startInfo.ArgumentList.Add(argument);
        if (!string.IsNullOrWhiteSpace(_options.FfprobePath)) { startInfo.ArgumentList.Add("-FfprobePath"); startInfo.ArgumentList.Add(_options.FfprobePath); }
        if (!string.IsNullOrWhiteSpace(_options.FfmpegPath)) { startInfo.ArgumentList.Add("-FfmpegPath"); startInfo.ArgumentList.Add(_options.FfmpegPath); }
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the local media engine.");
        using var cancellationRegistration = cancellationToken.Register(() => { try { onCancellation?.Invoke(); } catch { } });
        var outputTask = process.StandardOutput.ReadToEndAsync(); var errorTask = process.StandardError.ReadToEndAsync();
        while (!process.HasExited) { onPolling?.Invoke(); await Task.Delay(350); }
        var output = await outputTask; var errors = await errorTask;
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(output)) throw new InvalidOperationException(string.IsNullOrWhiteSpace(errors) ? "The local media engine returned no response." : errors.Trim());
        using var document = JsonDocument.Parse(output);
        if (document.RootElement.TryGetProperty("Error", out var error) && error.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(error.GetString())) throw new InvalidOperationException(error.GetString());
        return NormalizeForWeb(document.RootElement);
    }

    // The legacy PowerShell bridge emits PascalCase JSON while the browser API
    // follows ASP.NET Core's camelCase contract. JsonElement preserves the
    // original names when it is sent back through an endpoint, so normalise
    // the bridge result once at the boundary rather than teaching every web
    // workflow to understand two incompatible shapes.
    private static JsonElement NormalizeForWeb(JsonElement source)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteCamelCaseJson(writer, source);
        }
        using var normalized = JsonDocument.Parse(buffer.WrittenMemory);
        return normalized.RootElement.Clone();
    }

    private static void WriteCamelCaseJson(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject())
                {
                    writer.WritePropertyName(ToCamelCase(property.Name));
                    WriteCamelCaseJson(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray()) WriteCamelCaseJson(writer, item);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static string ToCamelCase(string name)
        => string.IsNullOrEmpty(name) || !char.IsUpper(name[0])
            ? name
            : char.ToLowerInvariant(name[0]) + name[1..];

    private static void ReadProgress(string progressPath, Action<ConversionProgress> reportProgress)
    {
        if (!File.Exists(progressPath)) return;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(progressPath));
            var root = document.RootElement;
            var percent = root.TryGetProperty("FilePercent", out var filePercent) && filePercent.ValueKind == JsonValueKind.Number ? filePercent.GetInt32() : 0;
            reportProgress(new ConversionProgress(root.GetProperty("Index").GetInt32(), root.GetProperty("Total").GetInt32(), root.TryGetProperty("Path", out var path) ? path.GetString() : null, percent));
        }
        catch (IOException) { } catch (JsonException) { } catch (KeyNotFoundException) { }
    }

    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
}
