using System.IO;

namespace FixMyVid.Next;

internal static class RestorationScratch
{
    internal static string Root => Path.Combine(Path.GetTempPath(), "FixMyVid");
    private const string Marker = ".work-lease";

    internal static FileStream OpenLease(string directory) =>
        new(Path.Combine(directory, Marker), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Delete);

    internal static int CleanOld(string directory, DateTime now)
    {
        var root = new DirectoryInfo(Path.GetFullPath(directory));
        if (!root.Exists || IsLink(root)) return 0;

        var removed = 0;
        foreach (var work in root.EnumerateDirectories("work-*"))
        {
            if (!Guid.TryParseExact(work.Name.AsSpan(5), "N", out _) ||
                work.Parent?.FullName != root.FullName || IsLink(work)) continue;
            try
            {
                var marker = new FileInfo(Path.Combine(work.FullName, Marker));
                if (!marker.Exists || IsLink(marker) || marker.LastWriteTimeUtc > now.AddHours(-48)) continue;
                using (new FileStream(marker.FullName, FileMode.Open, FileAccess.ReadWrite, FileShare.Delete))
                    if (ContainsLink(work)) continue;
                Directory.Delete(work.FullName, recursive: true);
                removed++;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return removed;
    }

    private static bool IsLink(FileSystemInfo entry) => (entry.Attributes & FileAttributes.ReparsePoint) != 0;

    private static bool ContainsLink(DirectoryInfo directory) =>
        directory.EnumerateFileSystemInfos().Any(entry => IsLink(entry) || entry is DirectoryInfo child && ContainsLink(child));
}
