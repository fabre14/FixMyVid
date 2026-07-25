using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.FileProviders;

using FixMyVid.LocalEngine;

var options = EngineOptions.Parse(args);
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, options.Port));
builder.Services.AddCors(cors => cors.AddPolicy("FixMyVidBrowser", policy => policy
    .SetIsOriginAllowed(IsTrustedBrowserOrigin)
    .AllowAnyHeader()
    .AllowAnyMethod()));
builder.Services.AddSingleton(options);
builder.Services.AddSingleton<JobStore>();
builder.Services.AddSingleton<LegacyBridge>();
builder.Services.AddSingleton<PairingState>();
builder.Services.AddSingleton<FolderGrantStore>();
builder.Services.AddSingleton<SubtitleUploadStore>();
var app = builder.Build();
// Use the executable directory rather than the current working directory:
// the launcher can be opened from anywhere, while the bundled dashboard
// always lives beside the local engine binaries.
var localDashboardDirectory = Path.Combine(AppContext.BaseDirectory, "wwwroot", "app");
if (Directory.Exists(localDashboardDirectory))
{
    var dashboardFiles = new PhysicalFileProvider(localDashboardDirectory);
    app.UseDefaultFiles(new DefaultFilesOptions
    {
        FileProvider = dashboardFiles,
        RequestPath = "/app"
    });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = dashboardFiles,
        RequestPath = "/app"
    });
    app.MapGet("/", () => Results.Redirect("/app/"));
}
app.UseCors("FixMyVidBrowser");

app.MapGet("/health", () => Results.Ok(new
{
    product = "Fix My Vid Local Engine",
    version = "0.1.5-alpha",
    loopbackOnly = true,
    mediaLeavesThisComputer = false,
    authentication = "required for media operations",
    pairing = "local one-time code required before a browser client receives a temporary token",
    ffprobeReady = !string.IsNullOrWhiteSpace(options.FfprobePath) && File.Exists(options.FfprobePath),
    ffprobe = !string.IsNullOrWhiteSpace(options.FfprobePath) && File.Exists(options.FfprobePath) ? "configured locally" : "not detected",
    ffmpegReady = !string.IsNullOrWhiteSpace(options.FfmpegPath) && File.Exists(options.FfmpegPath),
    ffmpeg = !string.IsNullOrWhiteSpace(options.FfmpegPath) && File.Exists(options.FfmpegPath) ? "configured locally" : "not detected",
    capabilities = new[] { "analyze", "profiles", "conversion-preview", "convert", "recover-incomplete", "cancel" }
}));

app.MapGet("/v1/pairing/status", (PairingState pairing) => Results.Ok(new { pairingRequired = pairing.PairingAvailable, pairedClients = pairing.ClientCount }));

app.MapPost("/v1/pairing/exchange", (PairingRequest request, PairingState pairing) =>
{
    return pairing.TryExchange(request, out var response) ? Results.Ok(response) : Results.StatusCode(StatusCodes.Status403Forbidden);
});

app.MapPost("/v1/folder-grants", (HttpRequest httpRequest, FolderGrantRequest request, EngineOptions engineOptions, FolderGrantStore grants) =>
{
    if (!HasLauncherToken(httpRequest, engineOptions.AccessToken)) return Results.Unauthorized();
    return grants.TryGrant(request.Folder, out var grantedFolder) ? Results.Ok(new { folder = grantedFolder }) : Results.BadRequest(new { error = "Choose an existing local folder." });
});

app.MapGet("/v1/folder-grants", (HttpRequest httpRequest, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    return Results.Ok(new { folders = grants.Roots });
});

app.MapGet("/v1/profiles", (HttpRequest httpRequest, EngineOptions engineOptions, PairingState pairing) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    return Results.Ok(new { profiles = ReadProfiles() });
});

app.MapGet("/v1/settings", async (HttpRequest httpRequest, EngineOptions engineOptions, PairingState pairing, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    try { return Results.Ok(await bridge.GetSettingsAsync(CancellationToken.None)); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPut("/v1/settings", async (HttpRequest httpRequest, SettingsRequest request, EngineOptions engineOptions, PairingState pairing, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    try
    {
        var saved = await bridge.SaveSettingsAsync(request, CancellationToken.None);
        var ffprobePath = saved.TryGetProperty("FfprobePath", out var ffprobe) ? ffprobe.GetString() : null;
        var ffmpegPath = saved.TryGetProperty("FfmpegPath", out var ffmpeg) ? ffmpeg.GetString() : null;
        engineOptions.UpdateToolPaths(ffprobePath, ffmpegPath);
        return Results.Ok(saved);
    }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/opensubtitles/search", async (HttpRequest httpRequest, OpenSubtitlesSearchRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, [request.FilePath], grants, out var error)) return Results.BadRequest(new { error });
    try { return Results.Ok(await bridge.SearchOpenSubtitlesAsync(request, CancellationToken.None)); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/opensubtitles/download", async (HttpRequest httpRequest, OpenSubtitlesDownloadRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, [request.FilePath], grants, out var error)) return Results.BadRequest(new { error });
    if (request.FileId <= 0) return Results.BadRequest(new { error = "Choose an OpenSubtitles result." });
    try { return Results.Ok(await bridge.DownloadOpenSubtitleAsync(request, CancellationToken.None)); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/analyze", (HttpRequest httpRequest, AnalyzeRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!grants.IsGranted(request.Folder)) return Results.BadRequest(new { error = "This folder has not been granted locally." });

    var job = jobs.CreateAnalysisJob();
    _ = Task.Run(async () =>
    {
        job.Status = "running";
        job.StartedAt = DateTimeOffset.UtcNow;
        try
        {
            job.Result = await bridge.AnalyzeAsync(request, progress => job.Progress = progress, job.Cancellation.Token);
            job.Status = "completed";
        }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception)
        {
            job.Status = "failed";
            job.Error = exception.Message;
        }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapPost("/v1/conversion-preview", async (HttpRequest httpRequest, ConversionRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessConversionRequest(request, grants, out var error)) return Results.BadRequest(new { error });
    try { return Results.Ok(await bridge.PreviewConversionsAsync(request, CancellationToken.None)); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/conversions", (HttpRequest httpRequest, ConversionRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessConversionRequest(request, grants, out var error)) return Results.BadRequest(new { error });
    if (!TryValidateConversionPreflight(request, engineOptions, out var preflightError)) return Results.BadRequest(new { error = preflightError });
    var job = jobs.CreateConversionJob();
    _ = Task.Run(async () =>
    {
        job.Status = "running";
        job.StartedAt = DateTimeOffset.UtcNow;
        try
        {
            job.Result = await bridge.ConvertAsync(request, progress => job.Progress = progress, job.Cancellation.Token);
            job.Status = "completed";
        }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception) { job.Status = "failed"; job.Error = exception.Message; }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapPost("/v1/recovery", (HttpRequest httpRequest, RecoveryRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (!TryValidateRecoveryPreflight(request, engineOptions, out var preflightError)) return Results.BadRequest(new { error = preflightError });
    var job = jobs.CreateJob("recover-incomplete");
    _ = Task.Run(async () =>
    {
        job.Status = "running"; job.StartedAt = DateTimeOffset.UtcNow;
        try { job.Result = await bridge.RecoverIncompleteAsync(request, progress => job.Progress = progress, job.Cancellation.Token); job.Status = "completed"; }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception) { job.Status = "failed"; job.Error = exception.Message; }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapPost("/v1/tracks/inspect", async (HttpRequest httpRequest, TrackInspectRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    try { return Results.Ok(await bridge.InspectTracksAsync(request, CancellationToken.None)); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/tracks/apply", (HttpRequest httpRequest, TrackApplyRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (request.VideoPositions is null || request.VideoPositions.Length == 0) return Results.BadRequest(new { error = "Keep at least one video track." });
    var job = jobs.CreateJob("tracks");
    _ = Task.Run(async () =>
    {
        job.Status = "running"; job.StartedAt = DateTimeOffset.UtcNow;
        try { job.Result = await bridge.ApplyTracksAsync(request, job.Cancellation.Token); job.Status = "completed"; }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception) { job.Status = "failed"; job.Error = exception.Message; }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapPost("/v1/language-profile", (HttpRequest httpRequest, LanguageProfileRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if ((request.AudioLanguages is null || request.AudioLanguages.Length == 0) && !request.KeepOtherAudio) return Results.BadRequest(new { error = "Choose at least one audio language." });
    var job = jobs.CreateJob("language-profile");
    _ = Task.Run(async () =>
    {
        job.Status = "running"; job.StartedAt = DateTimeOffset.UtcNow;
        try { job.Result = await bridge.ApplyLanguageProfileAsync(request, job.Cancellation.Token); job.Status = "completed"; }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception) { job.Status = "failed"; job.Error = exception.Message; }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapPost("/v1/subtitles/upload", async (HttpRequest httpRequest, EngineOptions engineOptions, PairingState pairing, SubtitleUploadStore uploads, CancellationToken cancellationToken) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!httpRequest.HasFormContentType) return Results.BadRequest(new { error = "Upload an SRT file as multipart form data." });
    try
    {
        var form = await httpRequest.ReadFormAsync(cancellationToken);
        var file = form.Files.GetFile("subtitle") ?? form.Files.FirstOrDefault();
        if (file is null) return Results.BadRequest(new { error = "Choose an SRT file." });
        var saved = await uploads.SaveSingleAsync(file, cancellationToken);
        return Results.Ok(new { uploadId = saved.Id, fileName = saved.FileName });
    }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/subtitles/batch-upload", async (HttpRequest httpRequest, EngineOptions engineOptions, PairingState pairing, SubtitleUploadStore uploads, CancellationToken cancellationToken) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!httpRequest.HasFormContentType) return Results.BadRequest(new { error = "Upload SRT files as multipart form data." });
    try
    {
        var form = await httpRequest.ReadFormAsync(cancellationToken);
        var saved = await uploads.SaveBatchAsync(form.Files, cancellationToken);
        return Results.Ok(new { uploadId = saved.Id, count = saved.Count });
    }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/subtitles/embed", (HttpRequest httpRequest, SubtitleEmbedRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, SubtitleUploadStore uploads, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (!uploads.TryGetFile(request.UploadId, out var srtPath) || srtPath is null) return Results.BadRequest(new { error = "The selected SRT upload is no longer available. Upload it again." });
    var job = jobs.CreateJob("embed-srt");
    _ = Task.Run(async () =>
    {
        job.Status = "running"; job.StartedAt = DateTimeOffset.UtcNow;
        try { job.Result = await bridge.EmbedSrtAsync(request, srtPath, job.Cancellation.Token); job.Status = "completed"; }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception) { job.Status = "failed"; job.Error = exception.Message; }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapPost("/v1/subtitles/batch-preview", async (HttpRequest httpRequest, SubtitleBatchRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, SubtitleUploadStore uploads, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (!uploads.TryGetFolder(request.UploadId, out var srtFolder) || srtFolder is null) return Results.BadRequest(new { error = "The selected SRT batch is no longer available. Upload it again." });
    try { return Results.Ok(await bridge.MatchSrtBatchAsync(request, srtFolder, CancellationToken.None)); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/subtitles/batch-embed", (HttpRequest httpRequest, SubtitleBatchRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, SubtitleUploadStore uploads, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (!uploads.TryGetFolder(request.UploadId, out var srtFolder) || srtFolder is null) return Results.BadRequest(new { error = "The selected SRT batch is no longer available. Upload it again." });
    var job = jobs.CreateJob("embed-srt-batch");
    _ = Task.Run(async () =>
    {
        job.Status = "running"; job.StartedAt = DateTimeOffset.UtcNow;
        try { job.Result = await bridge.EmbedSrtBatchAsync(request, srtFolder, job.Cancellation.Token); job.Status = "completed"; }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception) { job.Status = "failed"; job.Error = exception.Message; }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapPost("/v1/subtitles/extract", (HttpRequest httpRequest, SubtitleExtractRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (request.SubtitlePositions is null || request.SubtitlePositions.Length == 0) return Results.BadRequest(new { error = "Choose one or more subtitle tracks to extract." });
    var job = jobs.CreateJob("extract-subtitles");
    _ = Task.Run(async () =>
    {
        job.Status = "running"; job.StartedAt = DateTimeOffset.UtcNow;
        try { job.Result = await bridge.ExtractSubtitlesAsync(request, job.Cancellation.Token); job.Status = "completed"; }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception) { job.Status = "failed"; job.Error = exception.Message; }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapPost("/v1/rename/manual-preview", async (HttpRequest httpRequest, ManualRenameRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (string.IsNullOrWhiteSpace(request.SeriesName)) return Results.BadRequest(new { error = "Enter a series name." });
    try { return Results.Ok(await bridge.PreviewManualRenameAsync(request, CancellationToken.None)); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/rename/manual-apply", (HttpRequest httpRequest, ManualRenameRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (string.IsNullOrWhiteSpace(request.SeriesName)) return Results.BadRequest(new { error = "Enter a series name." });
    var job = jobs.CreateJob("rename-manual");
    _ = Task.Run(async () =>
    {
        job.Status = "running"; job.StartedAt = DateTimeOffset.UtcNow;
        try { job.Result = await bridge.ApplyManualRenameAsync(request, job.Cancellation.Token); job.Status = "completed"; }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception) { job.Status = "failed"; job.Error = exception.Message; }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapPost("/v1/rename/series-search", async (HttpRequest httpRequest, SeriesSearchRequest request, EngineOptions engineOptions, PairingState pairing, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!string.Equals(request.Provider, "TVmaze", StringComparison.OrdinalIgnoreCase)) return Results.BadRequest(new { error = "Only TVmaze is available in the web workspace until provider credentials are configured." });
    if (string.IsNullOrWhiteSpace(request.SeriesName)) return Results.BadRequest(new { error = "Enter a series name." });
    try { return Results.Ok(await bridge.SearchOnlineSeriesAsync(request with { Provider = "TVmaze" }, CancellationToken.None)); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/rename/online-preview", async (HttpRequest httpRequest, OnlineRenameRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (!string.Equals(request.Provider, "TVmaze", StringComparison.OrdinalIgnoreCase)) return Results.BadRequest(new { error = "Only TVmaze is available in the web workspace until provider credentials are configured." });
    try { return Results.Ok(await bridge.PreviewOnlineRenameAsync(request with { Provider = "TVmaze" }, CancellationToken.None)); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/rename/online-apply", (HttpRequest httpRequest, OnlineRenameRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants, JobStore jobs, LegacyBridge bridge) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!CanAccessFiles(request.Folder, request.FilePaths, grants, out var error)) return Results.BadRequest(new { error });
    if (!string.Equals(request.Provider, "TVmaze", StringComparison.OrdinalIgnoreCase)) return Results.BadRequest(new { error = "Only TVmaze is available in the web workspace until provider credentials are configured." });
    var job = jobs.CreateJob("rename-online");
    _ = Task.Run(async () =>
    {
        job.Status = "running"; job.StartedAt = DateTimeOffset.UtcNow;
        try { job.Result = await bridge.ApplyOnlineRenameAsync(request with { Provider = "TVmaze" }, job.Cancellation.Token); job.Status = "completed"; }
        catch (OperationCanceledException) { job.Status = "cancelled"; }
        catch (Exception exception) { job.Status = "failed"; job.Error = exception.Message; }
        finally { job.CompletedAt = DateTimeOffset.UtcNow; }
    });
    return Results.Accepted($"/v1/jobs/{job.Id}", new { jobId = job.Id, status = job.Status });
});

app.MapGet("/v1/jobs/{id}", (HttpRequest httpRequest, string id, EngineOptions engineOptions, PairingState pairing, JobStore jobs) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    return jobs.TryGet(id, out var job) ? Results.Ok(job) : Results.NotFound(new { error = "Job not found." });
});

app.MapGet("/v1/jobs", (HttpRequest httpRequest, EngineOptions engineOptions, PairingState pairing, JobStore jobs) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    return Results.Ok(new { jobs = jobs.GetRecent() });
});

app.MapDelete("/v1/jobs/{id}", (HttpRequest httpRequest, string id, EngineOptions engineOptions, PairingState pairing, JobStore jobs) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    return jobs.TryCancel(id, out _) ? Results.Accepted($"/v1/jobs/{id}", new { jobId = id, status = "cancelling" }) : Results.BadRequest(new { error = "This job cannot be cancelled." });
});

app.MapPost("/v1/open-folder", (HttpRequest httpRequest, FolderGrantRequest request, EngineOptions engineOptions, PairingState pairing, FolderGrantStore grants) =>
{
    if (!HasAuthorizedToken(httpRequest, engineOptions.AccessToken, pairing)) return Results.Unauthorized();
    if (!grants.IsGranted(request.Folder) || !Directory.Exists(request.Folder)) return Results.BadRequest(new { error = "Only a granted existing folder can be opened." });
    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", request.Folder) { UseShellExecute = true }); return Results.Ok(new { opened = request.Folder }); }
    catch (Exception exception) { return Results.BadRequest(new { error = exception.Message }); }
});

app.MapPost("/v1/internal/shutdown", (HttpRequest httpRequest, EngineOptions engineOptions, IHostApplicationLifetime lifetime) =>
{
    if (!HasLauncherToken(httpRequest, engineOptions.AccessToken)) return Results.Unauthorized();
    lifetime.StopApplication();
    return Results.Accepted();
});

Console.WriteLine($"Fix My Vid Local Engine listening on http://127.0.0.1:{options.Port}");
Console.WriteLine("Loopback-only mode is active. Browser clients must exchange a local pairing code before accessing media operations.");
await app.RunAsync();

static bool HasLauncherToken(HttpRequest request, string expectedToken)
{
    if (!request.Headers.TryGetValue("X-FixMyVid-Engine-Token", out var suppliedToken)) return false;
    var supplied = Encoding.UTF8.GetBytes(suppliedToken.ToString());
    var expected = Encoding.UTF8.GetBytes(expectedToken);
    return supplied.Length == expected.Length && CryptographicOperations.FixedTimeEquals(supplied, expected);
}

static bool HasAuthorizedToken(HttpRequest request, string launcherToken, PairingState pairing)
{
    if (!request.Headers.TryGetValue("X-FixMyVid-Engine-Token", out var suppliedToken)) return false;
    return HasLauncherToken(request, launcherToken) || pairing.IsClientToken(suppliedToken.ToString());
}

static bool IsTrustedBrowserOrigin(string origin)
{
    if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
    if (uri.Scheme == Uri.UriSchemeHttps && uri.Host.Equals("app.fixmyvid.com", StringComparison.OrdinalIgnoreCase)) return true;
    return uri.Scheme == Uri.UriSchemeHttp && (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase));
}

static IReadOnlyList<ProfileSummary> ReadProfiles()
{
    var profilePath = Path.Combine(AppContext.BaseDirectory, "FixMyVid.Legacy", "profiles.json");
    if (!File.Exists(profilePath)) return [];
    try
    {
        using var document = JsonDocument.Parse(File.ReadAllText(profilePath));
        if (!document.RootElement.TryGetProperty("profiles", out var profiles) || profiles.ValueKind != JsonValueKind.Array) return [];
        return profiles.EnumerateArray()
            .Select(profile => new ProfileSummary(
                profile.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
                profile.TryGetProperty("brand", out var brand) ? brand.GetString() ?? "" : "",
                profile.TryGetProperty("family", out var family) ? family.GetString() ?? "" : "",
                profile.TryGetProperty("name", out var name) ? name.GetString() ?? "" : ""))
            .Where(profile => !string.IsNullOrWhiteSpace(profile.Id))
            .ToArray();
    }
    catch (JsonException) { return []; }
}

static bool CanAccessConversionRequest(ConversionRequest request, FolderGrantStore grants, out string error)
    => CanAccessFiles(request.Folder, request.FilePaths, grants, out error);

static bool TryValidateConversionPreflight(ConversionRequest request, EngineOptions options, out string error)
{
    if (string.IsNullOrWhiteSpace(options.FfmpegPath) || !File.Exists(options.FfmpegPath)) { error = "FFmpeg must be configured before conversion can start."; return false; }
    try
    {
        var inputBytes = request.FilePaths.Sum(path => new FileInfo(path).Length);
        var root = Path.GetPathRoot(Path.GetFullPath(request.Folder));
        if (string.IsNullOrWhiteSpace(root)) { error = "The conversion output drive could not be identified."; return false; }
        var available = new DriveInfo(root).AvailableFreeSpace;
        var minimum = Math.Max(1L * 1024 * 1024 * 1024, (long)(inputBytes * 1.10));
        if (available < minimum)
        {
            error = $"Not enough free space for a safe conversion. At least {FormatBytes(minimum)} is required on the output drive; {FormatBytes(available)} is available.";
            return false;
        }
        error = string.Empty;
        return true;
    }
    catch (Exception exception) { error = $"Conversion preflight could not read the selected files: {exception.Message}"; return false; }
}

static bool TryValidateRecoveryPreflight(RecoveryRequest request, EngineOptions options, out string error)
{
    error = string.Empty;
    if (string.IsNullOrWhiteSpace(options.FfmpegPath) || !File.Exists(options.FfmpegPath))
    {
        error = "FFmpeg must be configured locally before a recovery can run.";
        return false;
    }
    if (string.IsNullOrWhiteSpace(options.FfprobePath) || !File.Exists(options.FfprobePath))
    {
        error = "FFprobe must be configured locally to validate a recovered file before it is kept.";
        return false;
    }
    if (request.FilePaths is null || request.FilePaths.Length == 0)
    {
        error = "Choose at least one local media file to recover.";
        return false;
    }
    try
    {
        var inputBytes = request.FilePaths.Sum(path => new FileInfo(path).Length);
        var driveRoot = Path.GetPathRoot(Path.GetFullPath(request.FilePaths[0]));
        var drive = new DriveInfo(driveRoot!);
        var requiredBytes = Math.Max(1_073_741_824L, (long)Math.Ceiling(inputBytes * 1.10));
        if (drive.AvailableFreeSpace < requiredBytes)
        {
            error = $"Recovery needs about {FormatBytes(requiredBytes)} of free space next to the source, but only {FormatBytes(drive.AvailableFreeSpace)} is available.";
            return false;
        }
        return true;
    }
    catch (Exception exception)
    {
        error = $"Could not check recovery storage: {exception.Message}";
        return false;
    }
}

static string FormatBytes(long bytes) => bytes >= 1024L * 1024 * 1024 ? $"{bytes / 1024d / 1024d / 1024d:0.0} GB" : $"{bytes / 1024d / 1024d:0} MB";

static bool CanAccessFiles(string folder, string[] filePaths, FolderGrantStore grants, out string error)
{
    error = "";
    if (string.IsNullOrWhiteSpace(folder) || !grants.IsGranted(folder)) { error = "This folder has not been granted locally."; return false; }
    if (filePaths is null || filePaths.Length == 0) { error = "Select one or more analyzed files for this action."; return false; }
    var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    foreach (var filePath in filePaths)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) { error = "One or more selected media files no longer exists."; return false; }
        var fullPath = Path.GetFullPath(filePath);
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !grants.IsGranted(fullPath)) { error = "Every selected file must remain inside a granted library folder."; return false; }
    }
    return true;
}
