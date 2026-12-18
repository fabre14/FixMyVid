using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FixMyVid.Next;

internal sealed record WorkflowPreset(Guid Id, string Name, string Description, JobKind Kind,
    RestorationOptions? Options = null, bool CropOnly = false, int? AudioTrack = null,
    string? Conversion = null, string Quality = "18", string Profile = "samsung_tizen_qled")
{
    public override string ToString() => Name;
}

internal sealed record WatchRule(Guid Id, string Input, string Output, string Extensions, Guid PresetId,
    bool Recursive = false, bool Enabled = false)
{
    public override string ToString() => $"{(Enabled ? "Active" : "Paused")} · {Input}";
}

internal sealed record AutomationCatalog(int Version, WorkflowPreset[] Presets, WatchRule[] Rules);

internal static class WorkflowJson
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    public static T Read<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? throw new InvalidDataException("Empty workflow file.");

    public static void Write<T>(string path, T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, data, Options);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { MediaBridge.TryDelete(temporary); }
    }
}

internal sealed class AutomationStore(string path)
{
    public AutomationCatalog Load()
    {
        if (!File.Exists(path)) return new(1, [], []);
        var result = WorkflowJson.Read<AutomationCatalog>(path);
        if (result.Version != 1 || result.Presets is null || result.Rules is null)
            throw new InvalidDataException("Unsupported workflow catalog.");
        if (result.Rules.Any(rule => rule is null) || result.Presets.Any(preset => preset is null))
            throw new InvalidDataException("A workflow entry is missing.");
        foreach (var preset in result.Presets) Validate(preset);
        ValidateRules(result);
        return result;
    }

    public void Save(AutomationCatalog catalog)
    {
        foreach (var preset in catalog.Presets) Validate(preset);
        ValidateRules(catalog);
        WorkflowJson.Write(path, catalog);
    }

    private static void ValidateRules(AutomationCatalog catalog)
    {
        if (catalog.Rules.Select(rule => rule.Id).Distinct().Count() != catalog.Rules.Length ||
            catalog.Presets.Select(preset => preset.Id).Distinct().Count() != catalog.Presets.Length)
            throw new InvalidDataException("Duplicate watch rule or preset identity.");
        foreach (var rule in catalog.Rules)
        {
            Validate(rule, catalog.Presets);
            if (catalog.Rules.Any(other => Within(other.Input, rule.Output) || Within(rule.Output, other.Input)))
                throw new InvalidDataException("A watched output folder cannot overlap any watch input.");
        }
    }

    private sealed record PresetFile(int Version, WorkflowPreset Preset);

    public static void Export(string path, WorkflowPreset preset)
    {
        Validate(preset);
        WorkflowJson.Write(path, new PresetFile(1, preset));
    }

    public static WorkflowPreset Import(string path)
    {
        var file = WorkflowJson.Read<PresetFile>(path);
        if (file.Version != 1 || file.Preset is null) throw new InvalidDataException("Unsupported preset file.");
        Validate(file.Preset);
        return file.Preset with { Id = Guid.NewGuid() };
    }

    public static void Validate(WorkflowPreset preset)
    {
        if (string.IsNullOrWhiteSpace(preset.Name) || preset.Name.Length > 100)
            throw new InvalidDataException("Give the preset a name of at most 100 characters.");
        switch (preset.Kind)
        {
            case JobKind.Conversion when preset.Conversion is "" or "RECOMMENDED" or "REMUX_CONTAINER" or "AUDIO" or "SUBS" or
                "AUDIO_SUBS" or "VIDEO" or "VIDEO_NO_SUBS" or "HDR10_SDR" or "HDR10_SDR_1080" or "HDR10_SDR_HEVC" or "DOVI_HDR10" or "DOVI_SDR":
                if (preset.Quality is "16" or "18" or "22" && !string.IsNullOrWhiteSpace(preset.Profile)) return;
                break;
            case JobKind.Loudness when preset.AudioTrack is >= -1:
                return;
            case JobKind.Restoration when preset.Options is { } options:
                if (Enum.IsDefined(options.Mode) && Enum.IsDefined(options.Fields) && Enum.IsDefined(options.Deinterlace) &&
                    Enum.IsDefined(options.PreCleanup) && Enum.IsDefined(options.DnnDevice) && Enum.IsDefined(options.Cleanup) &&
                    Enum.IsDefined(options.Codec) && Enum.IsDefined(options.Encoder) && options.TargetHeight is 720 or 1080 or 2160 &&
                    options.Denoise is -1 or 0 or 3 && options.LoudnessTrack is null or >= -1 && options.Track >= -1 &&
                    (!options.KeepHdr || options.PreCleanup == PreCleanupMode.Off) &&
                    (!preset.CropOnly || options.ApplyDetectedCrop)) return;
                break;
        }
        throw new InvalidDataException("This preset contains unsupported settings.");
    }

    public static void Validate(WatchRule rule, IReadOnlyList<WorkflowPreset> presets)
    {
        if (string.IsNullOrWhiteSpace(rule.Input) || string.IsNullOrWhiteSpace(rule.Output) ||
            !Path.IsPathFullyQualified(rule.Input) || !Path.IsPathFullyQualified(rule.Output) ||
            Within(rule.Input, rule.Output) || Within(rule.Output, rule.Input))
            throw new InvalidDataException("Use separate, non-overlapping input and output folders.");
        if (!presets.Any(preset => preset.Id == rule.PresetId) || string.IsNullOrWhiteSpace(rule.Extensions) || Extensions(rule).Count == 0)
            throw new InvalidDataException("Choose a preset and enter at least one file extension.");
    }

    private static bool Within(string root, string path)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path));
        return relative == "." || (relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
            !Path.IsPathRooted(relative));
    }

    public static HashSet<string> Extensions(WatchRule rule) => rule.Extensions
        .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(extension => "." + extension.TrimStart('.')).Where(extension => extension.Length > 1 && extension.Skip(1).All(char.IsAsciiLetterOrDigit))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static QueueRecipe Apply(WorkflowPreset preset, string source, string folder, bool recursive, string? output = null)
    {
        Validate(preset);
        return new(preset.Kind, source, folder, preset.Profile, recursive, AudioTrack: preset.AudioTrack,
            Conversion: preset.Conversion, Quality: preset.Quality, Destination: output, Preset: preset);
    }

    public static string? SourceStamp(FileInfo info)
    {
        try { return info.Exists ? $"{info.FullName.ToUpperInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}" : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}

internal sealed class WatchScanner
{
    private readonly Dictionary<(Guid Rule, string Key), DateTime> _observed = [];

    public void Scan(AutomationCatalog catalog, WorkflowQueue queue, DateTime now, CancellationToken token = default)
    {
        var observed = new HashSet<(Guid Rule, string Key)>();
        var jobs = new List<(string Stamp, string Receipt, QueueRecipe Recipe)>();
        foreach (var rule in catalog.Rules.Where(rule => rule.Enabled && IsRegularDirectory(rule.Input) && IsRegularDirectory(rule.Output)))
        {
            var preset = catalog.Presets.First(preset => preset.Id == rule.PresetId);
            var extensions = AutomationStore.Extensions(rule);
            var options = new EnumerationOptions { RecurseSubdirectories = rule.Recursive, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden };
            foreach (var source in Directory.EnumerateFiles(rule.Input, "*", options))
            {
                token.ThrowIfCancellationRequested();
                if (!extensions.Contains(Path.GetExtension(source)) || Path.GetFileName(source).StartsWith('.')) continue;
                try
                {
                    var info = new FileInfo(source);
                    if (info.Length == 0) continue;
                    if (AutomationStore.SourceStamp(info) is not { } key) continue;
                    var observation = (rule.Id, key);
                    observed.Add(observation);
                    if (!_observed.TryGetValue(observation, out var first)) { _observed[observation] = now; continue; }
                    if (now - first < TimeSpan.FromSeconds(10) || now - info.LastWriteTimeUtc < TimeSpan.FromSeconds(10)) continue;
                    using var read = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None);
                    info.Refresh();
                    if (key != AutomationStore.SourceStamp(info)) continue;
                    var receipt = $"{rule.Id:N}|{preset.Id:N}|{rule.Output.ToUpperInvariant()}|{key}";
                    jobs.Add((key, receipt, AutomationStore.Apply(preset, source, rule.Input, rule.Recursive, rule.Output)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        foreach (var entry in _observed.Keys.Where(key => !observed.Contains(key)).ToArray()) _observed.Remove(entry);
        token.ThrowIfCancellationRequested();
        if (jobs.Count > 0) queue.AddWatched(jobs, token);
    }

    private static bool IsRegularDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        for (var parent = directory; parent is not null; parent = parent.Parent)
            if (!parent.Exists || parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        return true;
    }
}
