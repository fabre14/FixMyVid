using System.Collections.Concurrent;

namespace FixMyVid.LocalEngine;

public sealed class SubtitleUploadStore : IDisposable
{
    private const long MaxFileBytes = 5 * 1024 * 1024;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FixMyVid", "subtitle-uploads", Guid.NewGuid().ToString("N"));
    private readonly ConcurrentDictionary<string, string> _uploads = new(StringComparer.Ordinal);

    public async Task<(string Id, string FileName)> SaveSingleAsync(IFormFile file, CancellationToken cancellationToken)
    {
        ValidateFile(file);
        var id = Guid.NewGuid().ToString("N");
        var directory = Path.Combine(_root, id);
        Directory.CreateDirectory(directory);
        var fileName = Path.GetFileName(file.FileName);
        var destination = Path.Combine(directory, fileName);
        await using var stream = File.Create(destination);
        await file.CopyToAsync(stream, cancellationToken);
        _uploads[id] = destination;
        return (id, fileName);
    }

    public async Task<(string Id, int Count)> SaveBatchAsync(IFormFileCollection files, CancellationToken cancellationToken)
    {
        if (files.Count == 0) throw new InvalidOperationException("Choose one or more SRT files.");
        if (files.Count > 500) throw new InvalidOperationException("A batch can contain at most 500 SRT files.");
        var id = Guid.NewGuid().ToString("N");
        var directory = Path.Combine(_root, id);
        Directory.CreateDirectory(directory);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            ValidateFile(file);
            var fileName = Path.GetFileName(file.FileName);
            if (!seen.Add(fileName)) throw new InvalidOperationException($"The batch contains duplicate subtitle names: {fileName}");
            await using var stream = File.Create(Path.Combine(directory, fileName));
            await file.CopyToAsync(stream, cancellationToken);
        }
        _uploads[id] = directory;
        return (id, files.Count);
    }

    public bool TryGetFile(string id, out string? path) => _uploads.TryGetValue(id, out path) && File.Exists(path);
    public bool TryGetFolder(string id, out string? path) => _uploads.TryGetValue(id, out path) && Directory.Exists(path);

    private static void ValidateFile(IFormFile file)
    {
        if (file is null || file.Length == 0) throw new InvalidOperationException("The SRT file is empty.");
        if (file.Length > MaxFileBytes) throw new InvalidOperationException("Each SRT file must be 5 MB or smaller.");
        if (!Path.GetExtension(file.FileName).Equals(".srt", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Only .srt subtitle files are accepted.");
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
    }
}
