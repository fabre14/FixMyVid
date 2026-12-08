using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace FixMyVid.Next;

internal enum RestorationMode { Lanczos, VideoAi, AnimationAi, AudioAi, Span, Cugan, Rife, Fsrcnnx, Anime4K, RnNoise, Dnn, Clean }

internal static class RestorationTools
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10) };
    private sealed record Package(string Folder, string Exe, string Url, string Sha256, bool Zip);
    private static readonly Package Video = new("realesrgan-0.2.5.0", "realesrgan-ncnn-vulkan.exe",
        "https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0/realesrgan-ncnn-vulkan-20220424-windows.zip",
        "ABC02804E17982A3BE33675E4D471E91EA374E65B70167ABC09E31ACB412802D", true);
    private static readonly Package Audio = new("deepfilter-0.5.6", "deep-filter.exe",
        "https://github.com/Rikorose/DeepFilterNet/releases/download/v0.5.6/deep-filter-0.5.6-x86_64-pc-windows-msvc.exe",
        "75E11FA16445F560CB6B021521DDB89E89270D13B83089705D98776F58FD7915", false);
    private static readonly Package Span = new("span-ncnn-vulkan-20240831-055257-windows", "span-ncnn-vulkan.exe",
        "https://github.com/TNTwise/SPAN-ncnn-vulkan/releases/download/20240831-055257/span-ncnn-vulkan-20240831-055257-windows.zip",
        "CE72105410046E78FCCD5A04498427538B0A20D8D30A1BC0F9F476BB9C8BFB6F", true);
    private static readonly Package Cugan = new("realcugan-ncnn-vulkan-20220728-windows", "realcugan-ncnn-vulkan.exe",
        "https://github.com/nihui/realcugan-ncnn-vulkan/releases/download/20220728/realcugan-ncnn-vulkan-20220728-windows.zip",
        "C6E08D46C11704B1E3A1ADA9DDD591CB5005F52F132136C8633BA25DEF400E01", true);
    private static readonly Package Rife = new("rife-ncnn-vulkan-20221029-windows", "rife-ncnn-vulkan.exe",
        "https://github.com/nihui/rife-ncnn-vulkan/releases/download/20221029/rife-ncnn-vulkan-20221029-windows.zip",
        "D8E4D772D26CD8006EF0AD0BC82EB191B53C68677D1AE2F42506D74CBBBEA606", true);
    private static readonly Package Fsrcnnx = new("fsrcnnx-1.1", "fsrcnnx.glsl",
        "https://github.com/igv/FSRCNN-TensorFlow/releases/download/1.1/FSRCNNX_x2_8-0-4-1.glsl",
        "E800DBC5C1C95185CC82216C597724533FF5F2880179F256EEF600F03E8DC2AE", false);
    private static readonly Package Anime4K = new("anime4k-4.0.1", "Anime4K_Upscale_CNN_x2_M.glsl",
        "https://github.com/bloc97/Anime4K/releases/download/v4.0.1/Anime4K_v4.0.zip",
        "139CD282086457C5ADC79CAF7B75B8B825091D71C9B54958C18745FEA62D7ED7", true);
    private static readonly Package RnNoise = new("rnnoise-bd", "bd.rnnn",
        "https://raw.githubusercontent.com/richardpl/arnndn-models/0fda24c46d78f0207d820bb970fbe85c1971b39c/bd.rnnn",
        "AE3F7411E1E6A884F839A4A145C394408398F09854DBC1216EE02FAAFC98A17B", false);
    internal static string Cache => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FixMyVid", "Restoration");
    private static Package For(RestorationMode mode) => mode switch
    {
        RestorationMode.AudioAi => Audio,
        RestorationMode.Span => Span,
        RestorationMode.Cugan => Cugan,
        RestorationMode.Rife => Rife,
        RestorationMode.Fsrcnnx => Fsrcnnx,
        RestorationMode.Anime4K => Anime4K,
        RestorationMode.RnNoise => RnNoise,
        _ => Video
    };

    public static bool IsAudio(RestorationMode mode) => mode is RestorationMode.AudioAi or RestorationMode.RnNoise;
    public static bool IsShader(RestorationMode mode) => mode is RestorationMode.Fsrcnnx or RestorationMode.Anime4K;
    public static bool NeedsComponent(RestorationMode mode) => mode is not (RestorationMode.Lanczos or RestorationMode.Clean);

    internal static string? FindRifeStream()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var local = Path.Combine(dir.FullName, "tools", "restoration", "rife-stream-win-x64", "fixmyvid-rife.exe");
            var models = Path.Combine(Path.GetDirectoryName(local)!, "rife-v4.6");
            if (File.Exists(local) && File.Exists(Path.Combine(models, "flownet.param")) &&
                File.Exists(Path.Combine(models, "flownet.bin"))) return local;
        }
        return null;
    }

    internal static string? FindUpscaleStream()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var executable = Path.Combine(dir.FullName, "tools", "restoration", "span-stream-win-x64", "fixmyvid-span.exe");
            if (File.Exists(executable)) return executable;
        }
        return null;
    }

    public static string? Find(RestorationMode mode)
    {
        if (!NeedsComponent(mode)) return null;
        if (mode == RestorationMode.Dnn)
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                var bundle = Path.Combine(dir.FullName, "tools", "restoration", "dnn-win-x64");
                var engine = Path.Combine(bundle, "ffmpeg-dnn.exe");
                if (File.Exists(engine) && File.Exists(Path.Combine(bundle, "espcn-onnx.onnx")) &&
                    File.Exists(Path.Combine(bundle, "espcn-openvino.onnx")))
                    return engine;
            }
            return null;
        }
        var package = For(mode);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var local = Path.Combine(dir.FullName, "tools", "restoration", package.Folder, package.Exe);
            if (File.Exists(local)) return local;
        }
        var installed = Path.Combine(Cache, package.Folder, package.Exe);
        return File.Exists(installed) ? installed : null;
    }

    public static async Task<string> InstallAsync(RestorationMode mode, CancellationToken token)
    {
        if (Find(mode) is { } existing) return existing;
        if (mode == RestorationMode.Dnn)
            throw new InvalidOperationException("The optional Windows x64 DNN component is missing from this copy of Fix My Vid.");
        var package = For(mode);
        var target = Path.Combine(Cache, package.Folder);
        var staging = Directory.CreateDirectory(Path.Combine(Cache, $".download-{Guid.NewGuid():N}")).FullName;
        var payload = Path.Combine(staging, "package");
        try
        {
            var downloaded = Path.Combine(staging, "download");
            using var response = await Client.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using (var file = File.Create(downloaded))
                await response.Content.CopyToAsync(file, token).ConfigureAwait(false);
            using (var file = File.OpenRead(downloaded))
                if (!Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false)).Equals(package.Sha256, StringComparison.Ordinal))
                    throw new InvalidDataException("The downloaded component did not match its verified hash.");
            Directory.CreateDirectory(payload);
            if (package.Zip) ZipFile.ExtractToDirectory(downloaded, payload);
            else File.Move(downloaded, Path.Combine(payload, package.Exe));
            token.ThrowIfCancellationRequested();
            var content = File.Exists(Path.Combine(payload, package.Exe)) ? payload : Path.Combine(payload, package.Folder);
            if (!File.Exists(Path.Combine(content, package.Exe))) throw new InvalidDataException("The component archive did not contain the required file.");
            try { Directory.Move(content, target); }
            catch (IOException) when (File.Exists(Path.Combine(target, package.Exe))) { }
            return Path.Combine(target, package.Exe);
        }
        finally { CleanScratch(staging); }
    }

    public static void CleanScratch(string directory)
    {
        try { Directory.Delete(directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
