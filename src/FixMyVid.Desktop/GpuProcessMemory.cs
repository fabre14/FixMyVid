using System.Runtime.InteropServices;

namespace FixMyVid.Next;

internal sealed class GpuProcessMemory : IDisposable
{
    private readonly nint _query;
    private readonly nint _counter;

    private GpuProcessMemory(nint query, nint counter) => (_query, _counter) = (query, counter);

    public static GpuProcessMemory? Open()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            if (PdhOpenQuery(null, 0, out var query) != 0) return null;
            if (PdhAddEnglishCounter(query, @"\GPU Process Memory(*)\Dedicated Usage", 0, out var counter) == 0)
                return new(query, counter);
            PdhCloseQuery(query);
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        return null;
    }

    public Dictionary<int, long>? Read()
    {
        const uint moreData = 0x800007d2;
        const uint formatLargeUnscaled = 0x00009400;
        if (PdhCollectQueryData(_query) != 0) return null;
        uint bytes = 0;
        if (PdhGetFormattedCounterArray(_counter, formatLargeUnscaled, ref bytes, out _, 0) != moreData || bytes == 0)
            return null;
        var buffer = Marshal.AllocHGlobal(checked((int)bytes));
        try
        {
            if (PdhGetFormattedCounterArray(_counter, formatLargeUnscaled, ref bytes, out var count, buffer) != 0)
                return null;
            var result = new Dictionary<int, long>();
            var stride = Marshal.SizeOf<CounterItem>();
            for (var index = 0; index < count; index++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + index * stride);
                if (item.Status > 1 || item.Value < 0 || Marshal.PtrToStringUni(item.Name) is not { } name ||
                    !name.StartsWith("pid_", StringComparison.OrdinalIgnoreCase)) continue;
                var end = name.IndexOf('_', 4);
                if (end > 4 && int.TryParse(name.AsSpan(4, end - 4), out var pid))
                    result[pid] = result.GetValueOrDefault(pid) + item.Value;
            }
            return result;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose() => PdhCloseQuery(_query);

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public nint Name;
        public uint Status;
        public long Value;
    }

    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? source, nuint data, out nint query);
    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(nint query, string path, nuint data, out nint counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static extern uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint bytes, out uint count, nint buffer);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(nint query);
}
