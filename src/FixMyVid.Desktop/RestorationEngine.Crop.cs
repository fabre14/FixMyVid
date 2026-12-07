using System.Globalization;
using System.Text.RegularExpressions;

namespace FixMyVid.Next;

internal readonly record struct VideoCrop(int Width, int Height, int X, int Y);

internal sealed partial class RestorationEngine
{
    internal static bool SupportsCrop(RestorationMedia media) =>
        media.Width >= 16 && media.Height >= 16 && media.Aspect > 0 && !media.Rotated && (!media.Hdr || CanToneMap(media));

    public async Task<VideoCrop?> DetectCropAsync(string source, RestorationMedia media, CancellationToken token)
    {
        if (!SupportsCrop(media) || media.Duration < 3) return null;
        var length = Math.Min(1.5, media.Duration * 0.18);
        VideoCrop? selected = null;
        foreach (var position in new[] { 0.22, 0.5, 0.76 })
        {
            var start = media.Duration * position - length / 2;
            var observations = await RunAsync(ffmpeg, ["-v", "error", "-nostdin", "-ss", Number(start), "-t", Number(length),
                "-i", source, "-map", "0:V:0", "-vf",
                "fps=12,cropdetect=limit=0.075:round=2:reset=1:skip=1,metadata=mode=print:file='pipe\\:1'",
                "-an", "-f", "null", "-"], token).ConfigureAwait(false);
            var samples = CropBounds().Matches(observations);
            if (samples.Count < 4) return null;
            foreach (Match match in samples)
            {
                var left = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                var right = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                var top = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
                var bottom = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
                if (left < 0 || top < 0 || right < left || bottom < top || right >= media.Width || bottom >= media.Height)
                    return null;
                // Expand to the nearest even edges. Never round inward into detected content.
                var x = left & ~1;
                var y = top & ~1;
                var crop = new VideoCrop(((right + 2) & ~1) - x, ((bottom + 2) & ~1) - y, x, y);
                if (!ValidCrop(media, crop) || !PairedBars(crop.X, media.Width - crop.X - crop.Width) ||
                    !PairedBars(crop.Y, media.Height - crop.Y - crop.Height) ||
                    selected is { } previous && previous != crop)
                    return null;
                selected = crop;
            }
        }
        return selected;
    }

    private static bool PairedBars(int start, int end) =>
        start == 0 && end == 0 || start >= 4 && end >= 4 && Math.Abs(start - end) <= 4;

    private static bool ValidCrop(RestorationMedia media, VideoCrop crop) =>
        crop.Width >= Math.Max(16, media.Width / 2) && crop.Height >= Math.Max(16, media.Height / 2) &&
        crop.X >= 0 && crop.Y >= 0 && ((crop.Width | crop.Height | crop.X | crop.Y) & 1) == 0 &&
        (long)crop.X + crop.Width <= media.Width && (long)crop.Y + crop.Height <= media.Height &&
        (crop.Width < media.Width || crop.Height < media.Height);

    internal static (RestorationMedia Media, string Filter) ApplyCrop(RestorationMedia media, VideoCrop? selection)
    {
        if (selection is not { } crop) return (media, "");
        if (!SupportsCrop(media) || !ValidCrop(media, crop))
            throw new InvalidOperationException("The selected crop is incompatible with the video dimensions, orientation or color.");
        var aspect = media.Aspect * media.Height / media.Width * crop.Width / crop.Height;
        return (media with { Width = crop.Width, Height = crop.Height, Aspect = aspect },
            $"crop={crop.Width}:{crop.Height}:{crop.X}:{crop.Y},");
    }

    [GeneratedRegex(@"lavfi\.cropdetect\.x1=(-?\d+)\s+lavfi\.cropdetect\.x2=(-?\d+)\s+lavfi\.cropdetect\.y1=(-?\d+)\s+lavfi\.cropdetect\.y2=(-?\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex CropBounds();
}
