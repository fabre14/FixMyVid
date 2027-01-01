using System.IO;

namespace FixMyVid.Next;

internal static class QueuedMediaJobs
{
    public static async Task<string> RunAsync(string script, QueueRecipe recipe,
        IProgress<RestorationProgress> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(recipe.Source)) throw new FileNotFoundException("Source file is missing.", recipe.Source);
        if(recipe.ReviewedText is {Count:>0} reviewed && recipe.Tracks is {} tracks)
        {
            var temp=Directory.CreateTempSubdirectory("FixMyVid-queue-");
            try{
                var paths=new Dictionary<int,string>();
                foreach(var (index,text) in reviewed){
                    Caption.Parse(text);
                    paths[index]=Path.Combine(temp.FullName,index+".srt");
                    await File.WriteAllTextAsync(paths[index],text,System.Text.Encoding.UTF8,token);
                }
                return await RunAsync(script,recipe with {Tracks=tracks with {Reviewed=paths}, ReviewedText=null},progress,token);
            }finally{temp.Delete(true);}
        }
        if (recipe.Kind == JobKind.Conversion)
        {
            var request = ConversionWorkspace.PrepareConversion(script, recipe.Folder, recipe.Profile, recipe.IncludeSubfolders,
                [new AnalysisItem { FilePath = recipe.Source, PendingTracks = recipe.Tracks, Extras = recipe.Extras }], recipe.Conversion, recipe.Quality);
            if (recipe.Destination is { } destination)
            {
                request.ArgumentList.Add("-BridgeOutputRoot");
                request.ArgumentList.Add(destination);
            }
            progress.Report(new("Converting"));
            var result = await new MediaTask().RunAsync<ConversionResponse>(request,
                update => progress.Report(new("Converting", update.FilePercent)), token);
            if (result.Converted != 1)
            {
                token.ThrowIfCancellationRequested();
                throw new InvalidOperationException("The conversion did not create an output.");
            }
            return result.OutputPaths.SingleOrDefault() ?? recipe.OutputFolder;
        }
        var engine = await MediaBridge.OpenEngineAsync(script, recipe.Folder, recipe.Profile, recipe.IncludeSubfolders);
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
                MediaBridge.TryCleanStaging(staging);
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
        return await engine.RestoreAsync(restoration with { Source = recipe.Source, OutputDirectory = recipe.Destination }, media, progress, token);
    }
}
