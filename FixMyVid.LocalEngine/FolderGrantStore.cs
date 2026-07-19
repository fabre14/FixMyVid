namespace FixMyVid.LocalEngine;

public sealed record FolderGrantRequest(string Folder);

public sealed class FolderGrantStore
{
    private readonly object _sync = new();
    private readonly List<string> _roots = [];

    public IReadOnlyList<string> Roots { get { lock (_sync) return _roots.ToList(); } }

    public bool TryGrant(string folder, out string? normalizedPath)
    {
        normalizedPath = null;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return false;
        var fullPath = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        lock (_sync)
        {
            if (!_roots.Contains(fullPath, StringComparer.OrdinalIgnoreCase)) _roots.Add(fullPath);
        }
        normalizedPath = fullPath;
        return true;
    }

    public bool IsGranted(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return false;
        var candidate = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        lock (_sync)
        {
            return _roots.Any(root => candidate.Equals(root, StringComparison.OrdinalIgnoreCase) || candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        }
    }
}
