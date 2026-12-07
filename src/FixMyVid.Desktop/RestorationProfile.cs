using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FixMyVid.Next;

internal sealed record RestorationStageTiming(string Stage, double ProcessSeconds, double CpuSeconds,
    double? NativeLoadSeconds, double? NativeInferenceSeconds, long? InferredFrames,
    double? FfmpegDecodeSeconds, double? FfmpegEncodeSeconds, double? FfmpegFlushSeconds);

internal sealed record RestorationMemoryWindow(double StartSeconds, double EndSeconds, int Samples,
    long PeakWorkingSetBytes, long? PeakDedicatedVideoBytes, long MedianWorkingSetBytes, long? MedianDedicatedVideoBytes);

internal sealed record RestorationStageMemory(string Stage, long PeakWorkingSetBytes, long? PeakDedicatedVideoBytes);

internal sealed record RestorationProfileReport(double SetupSeconds, double? FinalizationSeconds,
    RestorationStageTiming[] Stages, RestorationMemoryWindow[] MemoryWindows, RestorationStageMemory[] MemoryByStage,
    long? PeakWorkingSetBytes, long? PeakDedicatedVideoBytes, int DedicatedVideoSamples, string DedicatedVideoStatus);

internal sealed partial class RestorationProfile : IAsyncDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly Dictionary<int, string> _active = [];
    private readonly List<RestorationStageTiming> _stages = [];
    private readonly List<MemorySample> _samples = [];
    private readonly Dictionary<string, RestorationStageMemory> _stagePeaks = [];
    private readonly Task _sampling;
    private double? _firstProcess;
    private double? _finalEncodeExit;
    private double? _completed;
    private bool _counterOpened;

    private readonly record struct MemorySample(double Seconds, long WorkingSet, long? DedicatedVideo);

    public RestorationProfile() => _sampling = Task.Run(SampleAsync);

    public async Task<string> WatchAsync(Process process, string stage, bool ffmpeg = false)
    {
        var started = _clock.Elapsed.TotalSeconds;
        lock (_gate)
        {
            _firstProcess ??= started;
            _active.Add(process.Id, stage);
        }
        var error = new StringBuilder();
        long decode = 0, encode = 0, flush = 0;
        bool hasDecode = false, hasEncode = false, hasFlush = false;
        long? nativeLoad = null, nativeInference = null, frames = null;
        var pid = process.Id;
        try
        {
            while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (line.StartsWith("FIXMYVID_PROFILE ", StringComparison.Ordinal))
                {
                    var fields = line.Split(' ');
                    if (fields.Length == 4 && long.TryParse(fields[1], out var load) && load >= 0 &&
                        long.TryParse(fields[2], out var inference) && inference >= 0 &&
                        long.TryParse(fields[3], out var frameCount) && frameCount >= 0)
                        (nativeLoad, nativeInference, frames) = (load, inference, frameCount);
                    continue;
                }
                if (ffmpeg && line.StartsWith("bench:", StringComparison.Ordinal))
                {
                    var match = BenchLine().Match(line);
                    if (match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var us))
                    {
                        switch (match.Groups[2].Value)
                        {
                            case "decode_video": decode += us; hasDecode = true; break;
                            case "encode_video": encode += us; hasEncode = true; break;
                            case "flush_video": flush += us; hasFlush = true; break;
                        }
                    }
                    continue;
                }
                if (error.Length > 24000) error.Remove(0, error.Length - 16000);
                error.AppendLine(line);
            }

            await process.WaitForExitAsync().ConfigureAwait(false);
            var exit = _clock.Elapsed.TotalSeconds;
            var cpu = process.TotalProcessorTime.TotalSeconds;
            lock (_gate)
            {
                _stages.Add(new(stage, exit - started, cpu, nativeLoad / 1e6, nativeInference / 1e6, frames,
                    hasDecode ? decode / 1e6 : null, hasEncode ? encode / 1e6 : null, hasFlush ? flush / 1e6 : null));
                if (stage == "Final encoder") _finalEncodeExit = exit;
            }
            return error.ToString();
        }
        finally { lock (_gate) _active.Remove(pid); }
    }

    public void Complete() => _completed = _clock.Elapsed.TotalSeconds;

    public RestorationProfileReport Report()
    {
        lock (_gate)
        {
            var samples = _samples.ToArray();
            var span = samples.Length == 0 ? 0 : samples[^1].Seconds - samples[0].Seconds;
            var windows = span <= 0 ? [] : samples.GroupBy(sample =>
                Math.Min(3, (int)((sample.Seconds - samples[0].Seconds) * 4 / span)))
                .Select(group => new RestorationMemoryWindow(group.First().Seconds, group.Last().Seconds, group.Count(),
                    group.Max(x => x.WorkingSet), group.Max(x => x.DedicatedVideo),
                    Median(group.Select(x => x.WorkingSet)), NullableMedian(group.Select(x => x.DedicatedVideo)))).ToArray();
            var gpuSamples = samples.Count(x => x.DedicatedVideo.HasValue);
            return new(_firstProcess ?? 0, _completed.HasValue && _finalEncodeExit.HasValue
                    ? Math.Max(0, _completed.Value - _finalEncodeExit.Value) : null,
                _stages.ToArray(), windows, _stagePeaks.Values.OrderBy(x => x.Stage).ToArray(),
                samples.Length > 0 ? samples.Max(x => x.WorkingSet) : null,
                samples.Length > 0 ? samples.Max(x => x.DedicatedVideo) : null, gpuSamples,
                gpuSamples > 0 ? "Sampled" : _counterOpened ? "No matching GPU process data" : "Counter unavailable");
        }
    }

    private static long Median(IEnumerable<long> values)
    {
        var sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
    }

    private static long? NullableMedian(IEnumerable<long?> values)
    {
        var present = values.OfType<long>().ToArray();
        return present.Length > 0 ? Median(present) : null;
    }

    private async Task SampleAsync()
    {
        using var gpu = GpuProcessMemory.Open();
        lock (_gate) _counterOpened = gpu is not null;
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token).ConfigureAwait(false))
            {
                KeyValuePair<int, string>[] active;
                lock (_gate) active = _active.ToArray();
                if (active.Length == 0) continue;
                var dedicated = gpu?.Read();
                long ram = 0;
                long? vram = null;
                var byStage = new Dictionary<string, (long Ram, long? Vram)>();
                foreach (var (pid, stage) in active)
                {
                    try
                    {
                        using var process = Process.GetProcessById(pid);
                        if (process.HasExited) continue;
                        var workingSet = process.WorkingSet64;
                        ram += workingSet;
                        var memory = byStage.GetValueOrDefault(stage);
                        memory.Ram += workingSet;
                        if (dedicated?.TryGetValue(pid, out var bytes) == true)
                        {
                            vram = (vram ?? 0) + bytes;
                            memory.Vram = (memory.Vram ?? 0) + bytes;
                        }
                        byStage[stage] = memory;
                    }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
                if (ram == 0) continue;
                lock (_gate)
                {
                    _samples.Add(new(_clock.Elapsed.TotalSeconds, ram, vram));
                    foreach (var (stage, memory) in byStage)
                    {
                        var peak = _stagePeaks.GetValueOrDefault(stage);
                        var video = memory.Vram is { } measured
                            ? Math.Max(measured, peak?.PeakDedicatedVideoBytes ?? 0) : peak?.PeakDedicatedVideoBytes;
                        _stagePeaks[stage] = new(stage, Math.Max(memory.Ram, peak?.PeakWorkingSetBytes ?? 0), video);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        try { await _sampling.ConfigureAwait(false); }
        finally { _stop.Dispose(); }
    }

    [GeneratedRegex(@"\b(\d+)\s+real\s+(decode_video|encode_video|flush_video)\b", RegexOptions.CultureInvariant)]
    private static partial Regex BenchLine();
}
