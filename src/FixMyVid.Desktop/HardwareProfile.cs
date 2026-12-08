using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace FixMyVid.Next;

internal sealed record HardwareProfile(long? FreeRamMiB, long? FreeVramMiB)
{
    internal int RecommendConcurrency(int width, int height, bool heavy)
    {
        if (FreeRamMiB is not long ram || FreeVramMiB is not long gpu || width <= 0 || height <= 0) return 1;
        var pixels = (long)width * height;
        var units = Math.Max(1L, (pixels + 2_073_599) / 2_073_600);
        var gpuPerJob = units * (heavy ? 3072 : 2048);
        var ramPerJob = units * 2048;
        return (int)Math.Clamp(Math.Min(Math.Max(0, gpu - 1024) / gpuPerJob,
            Math.Max(0, ram - 2048) / ramPerJob), 1, 4);
    }

    internal static async Task<HardwareProfile> ReadAsync()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        long? ram = OperatingSystem.IsWindows() && GlobalMemoryStatusEx(ref memory)
            ? (long)(memory.AvailablePhysical / 1_048_576) : null;
        long? vram = null;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var windowsTool = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            var programFilesTool = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe");
            var tool = new[] { windowsTool, programFilesTool }.FirstOrDefault(File.Exists);
            if (tool is null) return new(ram, null);
            var info = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            info.ArgumentList.Add("--query-gpu=memory.free");
            info.ArgumentList.Add("--format=csv,noheader,nounits");
            using var process = Process.Start(info);
            if (process is null) return new(ram, null);
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                var rows = (await output.ConfigureAwait(false)).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                if (process.ExitCode == 0 && rows.Length == 1 &&
                    long.TryParse(rows[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var free) && free >= 0)
                    vram = free;
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill();
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { }
        return new(ram, vram);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, ExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
