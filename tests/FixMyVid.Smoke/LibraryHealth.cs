using System.IO;
using FixMyVid.Next;

internal static partial class Program
{
    private static async Task LibraryHealthWorkflow()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "health")).FullName;
        var valid = Path.Combine(folder, "valid.mp4");
        var abnormal = Path.Combine(folder, "abnormal.mp4");
        var broken = Path.Combine(folder, "truncated.mp4");
        try
        {
            await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=160x90:r=12:d=4",
                "-f", "lavfi", "-i", "sine=d=4", "-c:v", "libx264", "-c:a", "aac", valid);
            await Run(ffmpeg, "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=160x90:r=12:d=4",
                "-itsoffset", "1.25", "-f", "lavfi", "-i", "anullsrc=r=48000:d=1",
                "-c:v", "libx264", "-c:a", "aac", "-bsf:v", "h264_metadata=colour_primaries=1:transfer_characteristics=16:matrix_coefficients=1", abnormal);
            var original = File.ReadAllBytes(valid);
            File.WriteAllBytes(broken, original[..(original.Length / 2)]);
            var engine = new RestorationEngine(ffmpeg, ffprobe);
            foreach (var deep in new[] { false, true })
            {
                var healthy = await engine.CheckHealthAsync(valid, deep, CancellationToken.None);
                Check(healthy.Severity == HealthSeverity.OK && healthy.Deep == deep, $"Integrity accepts valid video and audio (deep={deep})");
            }
            var warnings = await engine.CheckHealthAsync(abnormal, true, CancellationToken.None);
            Check(warnings.Severity == HealthSeverity.Warning && warnings.Summary.Contains("silent") &&
                warnings.Summary.Contains("relative to video") && warnings.Summary.Contains("duration differs") &&
                warnings.Summary.Contains("HDR transfer"), $"Integrity reports track silence, offset, duration and inconsistent HDR ({warnings.Summary})");
            var corrupt = await engine.CheckHealthAsync(broken, false, CancellationToken.None);
            Check(corrupt.Severity == HealthSeverity.Error && corrupt.Summary.Contains("decode failed"), "Integrity rejects a truncated MP4");
            Check(File.ReadAllBytes(valid).SequenceEqual(original), "Integrity scanning leaves the original bytes intact");
        }
        finally
        {
            foreach (var path in new[] { valid, abnormal, broken }) File.Delete(path);
            Directory.Delete(folder);
        }
    }
}
