using System.IO;
using System.Text.Json;

namespace FixMyVid.Next;

internal static class QueuedMediaJobs
{
    public static async Task<string> RunAsync(string script, QueueRecipe recipe,
        IProgress<RestorationProgress> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(recipe.Source)) throw new FileNotFoundException("Source file is missing.", recipe.Source);
        if (recipe.Kind == JobKind.Conversion)
        {
            var request = ConversionWorkspace.PrepareConversion(script, recipe.Folder, recipe.Profile, recipe.IncludeSubfolders,
                [new AnalysisItem { FilePath = recipe.Source }], recipe.Conversion, recipe.Quality);
            var signal = Path.Combine(Path.GetTempPath(), $"FixMyVid_queue_{Guid.NewGuid():N}.signal");
            var status = signal + ".json";
            request.ArgumentList.Add("-BridgeCancelSignalPath");
            request.ArgumentList.Add(signal);
            request.ArgumentList.Add("-BridgeProgressPath");
            request.ArgumentList.Add(status);
            if (recipe.Destination is { } destination)
            {
                request.ArgumentList.Add("-BridgeOutputRoot");
                request.ArgumentList.Add(destination);
            }
            using var progressStop = new CancellationTokenSource();
            var monitor = MonitorConversionAsync(status, progress, progressStop.Token);
            try
            {
                using var stop = token.Register(() => File.WriteAllText(signal, "cancel"));
                progress.Report(new("Converting"));
                var result = await MediaBridge.RunAsync<ConversionResponse>(request);
                if (result.Converted != 1)
                {
                    token.ThrowIfCancellationRequested();
                    throw new InvalidOperationException("The conversion did not create an output.");
                }
                return recipe.OutputFolder;
            }
            catch (InvalidOperationException) when (token.IsCancellationRequested)
            { throw new OperationCanceledException(token); }
            finally
            {
                await progressStop.CancelAsync();
                await monitor;
                MediaBridge.TryDelete(signal);
                MediaBridge.TryDelete(status);
            }
        }
        var settings = await MediaBridge.RunAsync<SettingsBridgeResponse>(
            MediaBridge.CreateRequest(script, "-BridgeGetSettings", recipe.Folder, recipe.Profile, recipe.IncludeSubfolders));
        if (!StudioWorkspace.HasFfmpeg(settings)) throw new InvalidOperationException("Configure FFmpeg and FFprobe in Settings.");
        var engine = new RestorationEngine(settings.FfmpegDetected, settings.FfprobeDetected);
        if (recipe.Kind == JobKind.WebExport)
            return await engine.ExportWebAsync(recipe.Source, recipe.OutputFolder,
                recipe.WebExport ?? throw new InvalidOperationException("Missing web export settings."), progress, token);
        if (recipe.Kind == JobKind.Segment)
        {
            var segment = recipe.Segment ?? throw new InvalidOperationException("Missing segment range.");
            progress.Report(new("Extracting segment"));
            if (recipe.Preset is not { } pipeline)
                return await engine.ExportSegmentAsync(recipe.Source, segment, recipe.OutputFolder, token);
            var staging = Directory.CreateTempSubdirectory("FixMyVid-segment-");
            try
            {
                var clip = await engine.ExportSegmentAsync(recipe.Source, segment, staging.FullName, token);
                return await RunAsync(script, AutomationStore.Apply(pipeline, clip, staging.FullName, false,
                    recipe.OutputFolder), progress, token);
            }
            finally
            {
                foreach (var file in staging.EnumerateFiles()) MediaBridge.TryDelete(file.FullName);
                staging.Delete();
            }
        }
        if (recipe.Kind == JobKind.Loudness)
            return await engine.NormalizeAudioAsync(recipe.Source, recipe.AudioTrack!.Value, progress, token, recipe.Destination);
        var media = await engine.InspectAsync(recipe.Source, token);
        var fields = recipe.Preset?.Options?.Fields ?? recipe.Restoration?.Fields ?? FieldTreatment.Automatic;
        var mode = recipe.Preset?.Options?.Mode ?? recipe.Restoration?.Mode ?? RestorationMode.Lanczos;
        if (fields == FieldTreatment.Automatic && !RestorationTools.IsAudio(mode))
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(9));
            try { media = media with { Diagnosis = await engine.DiagnoseFieldsAsync(recipe.Source, media, limit.Token) }; }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is OperationCanceledException or InvalidOperationException) { }
        }
        var restoration = recipe.Restoration;
        if (recipe.Preset is { Options: { } options } preset)
        {
            var workspace = new RestorationWorkspace(recipe.Source, media, cropOnly: preset.CropOnly);
            if (options.ApplyDetectedCrop)
            {
                progress.Report(new("Detecting persistent black bars"));
                workspace.DetectedCrop = await engine.DetectCropAsync(recipe.Source, media, token);
                if (workspace.DetectedCrop is null) throw new InvalidOperationException("This preset requires a safe detected crop.");
            }
            if (!RestorationTools.IsAudio(options.Mode) && options.KeepHdr && media.Hdr && !workspace.CanKeepHdr)
                throw new InvalidOperationException("This source cannot preserve HDR10 with the selected preset.");
            var state = workspace.Evaluate(options, RestorationTools.Find(RestorationMode.Dnn) is not null);
            restoration = state.Request ?? throw new InvalidOperationException(state.Error);
        }
        if (restoration is null) throw new InvalidOperationException("Missing restoration settings.");
        return await engine.RestoreAsync(restoration with { OutputDirectory = recipe.Destination }, media, progress, token);
    }

    private static async Task MonitorConversionAsync(string path, IProgress<RestorationProgress> progress, CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                try
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (JsonSerializer.Deserialize<ConversionProgress>(stream) is { } update)
                        progress.Report(new("Converting", Math.Clamp(update.FilePercent, 0, 100)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}
