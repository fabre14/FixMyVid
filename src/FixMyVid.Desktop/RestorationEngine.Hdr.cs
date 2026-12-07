using System.IO;
using System.Text.Json;

namespace FixMyVid.Next;

internal sealed partial class RestorationEngine
{
    internal static bool SupportsHdrRestoration(RestorationMode mode) => mode is RestorationMode.Lanczos or RestorationMode.Clean;
    internal static bool CanKeepHdr(RestorationMedia media) => CanToneMap(media) && media.TenBit && !media.Hdr10Plus;

    private sealed record HdrSideData(string[] StreamMastering, string[] FrameMastering, string[] StreamLight,
        string[] FrameLight, bool Dynamic, bool HdrFrames);

    private async Task<HdrSideData> ReadHdrSideDataAsync(string file, CancellationToken token)
    {
        var json = await RunAsync(ffprobe, ["-v", "error", "-select_streams", "V:0", "-read_intervals", "%+#32",
            "-show_streams", "-show_frames", "-show_entries",
            "stream_side_data:frame=pix_fmt,color_space,color_transfer,color_primaries,color_range:frame_side_data", "-of", "json", file],
            token).ConfigureAwait(false);
        using var probe = JsonDocument.Parse(json);
        var streamMastering = new HashSet<string>();
        var frameMastering = new HashSet<string>();
        var streamLight = new HashSet<string>();
        var frameLight = new HashSet<string>();
        var dynamic = false;
        var frameCount = 0;
        var hdrFrames = true;
        foreach (var section in new[] { "streams", "frames" })
        {
            if (!probe.RootElement.TryGetProperty(section, out var entries)) continue;
            var isFrame = section == "frames";
            var mastering = isFrame ? frameMastering : streamMastering;
            var light = isFrame ? frameLight : streamLight;
            foreach (var entry in entries.EnumerateArray())
            {
                if (isFrame)
                {
                    frameCount++;
                    hdrFrames &= Read(entry, "color_space") == "bt2020nc" && Read(entry, "color_primaries") == "bt2020" &&
                        Read(entry, "color_transfer") == "smpte2084" && Read(entry, "color_range") == "tv" &&
                        Read(entry, "pix_fmt") is "yuv420p10le" or "yuv420p10be" or "p010le" or "p010be";
                }
                if (!entry.TryGetProperty("side_data_list", out var sideData)) continue;
                foreach (var item in sideData.EnumerateArray())
                {
                    var type = Read(item, "side_data_type");
                    if (type.Contains("Mastering display", StringComparison.OrdinalIgnoreCase))
                        mastering.Add(string.Join(",", new[] { "red_x", "red_y", "green_x", "green_y", "blue_x", "blue_y",
                            "white_point_x", "white_point_y", "min_luminance", "max_luminance" }.Select(key => Read(item, key))));
                    else if (type.Contains("Content light level", StringComparison.OrdinalIgnoreCase))
                    {
                        var max = Read(item, "max_content");
                        var avg = Read(item, "max_average");
                        if (Numeric(max) > 0 || Numeric(avg) > 0) light.Add($"{max},{avg}");
                    }
                    else if (type.Contains("HDR10+", StringComparison.OrdinalIgnoreCase) || type.Contains("2094-40", StringComparison.OrdinalIgnoreCase) ||
                        type.Contains("Dolby Vision", StringComparison.OrdinalIgnoreCase) || type.Contains("DOVI", StringComparison.OrdinalIgnoreCase))
                        dynamic = true;
                }
            }
        }
        return new(streamMastering.ToArray(), frameMastering.ToArray(), streamLight.ToArray(), frameLight.ToArray(),
            dynamic, frameCount > 0 && hdrFrames);
    }

    private async Task ValidateHdrRestorationAsync(string output, RestorationMedia result, RestorationMode mode,
        HdrSideData source, CancellationToken token)
    {
        if (!CanToneMap(result) || !result.TenBit || result.Codec != "hevc")
            throw new InvalidDataException("The restored video did not retain HEVC HDR10 signaling.");
        var actual = await ReadHdrSideDataAsync(output, token).ConfigureAwait(false);
        var mastering = source.FrameMastering.FirstOrDefault() ?? source.StreamMastering.FirstOrDefault();
        var light = source.FrameLight.FirstOrDefault() ?? source.StreamLight.FirstOrDefault();
        if (!actual.HdrFrames || actual.Dynamic ||
            (mastering is not null && (actual.FrameMastering.Length == 0 ||
                actual.FrameMastering.Concat(actual.StreamMastering).Any(value => !SameMasteringDisplay(mastering, value)))) ||
            (mode == RestorationMode.Lanczos && light is not null && (actual.FrameLight.Length == 0 ||
                actual.FrameLight.Concat(actual.StreamLight).Any(value => value != light))) ||
            (mode == RestorationMode.Clean && (actual.FrameLight.Length > 0 || actual.StreamLight.Length > 0)))
            throw new InvalidDataException("The exported HDR10 metadata could not be verified. Try the software encoder.");
    }

    private static bool SameMasteringDisplay(string source, string output)
    {
        if (source == output) return true;
        if (output.Length == 0) return false;
        var converted = output.Split(',');
        var original = source.Split(',');
        return original.Length == converted.Length &&
            original.Zip(converted).All(pair => Math.Abs(Ratio(pair.First, '/') - Ratio(pair.Second, '/')) < 0.000001);
    }
}
