using System.IO;

namespace FixMyVid.Next;

internal sealed partial class RestorationEngine
{
    internal async Task<byte[]> ReadSplitFrameAsync(string source, double seconds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var process = Start(ffmpeg, ["-nostdin", "-v", "error", "-ss", Seconds(seconds), "-i", source,
            "-map", "0:V:0", "-frames:v", "1", "-vf", "scale=320:180:force_original_aspect_ratio=decrease,setsar=1",
            "-c:v", "png", "-threads:v", "1", "-f", "image2pipe", "pipe:1"]);
        using var stop = token.Register(() => Stop(process));
        using var frame = new MemoryStream();
        await Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(frame, token),
            CheckExitAsync(process, process.StandardError.ReadToEndAsync(token), token)).ConfigureAwait(false);
        return frame.ToArray();
    }
}
