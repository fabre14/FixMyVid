using System.Diagnostics;

namespace FixMyVid.Next;

internal sealed class RestorationMetrics(bool profile = false)
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _firstOutput;
    private TimeSpan _lastOutput;
    private int _firstFrames;
    private byte[]? _previousLuma;
    private int _motionFrames;
    private int _lowMotionFrames;

    public bool Profile { get; } = profile;
    public TimeSpan Total { get; private set; }
    public TimeSpan Startup => _firstOutput;
    public TimeSpan PngEncodeCpu { get; set; }
    public TimeSpan EncoderCpu { get; set; }
    public TimeSpan PngReadWriteWall { get; set; }
    public TimeSpan ModelCliWall { get; set; }
    public long PeakBatchBytes { get; set; }
    public int OutputFrames { get; private set; }
    public int RifeInterpolated { get; private set; }
    public int RifeCutRepeats { get; private set; }
    public int RifeEndRepeats { get; private set; }
    public double PreparedFps { get; set; }
    public double OutputFps { get; set; }
    public double OutputDuration { get; private set; }
    public bool DownloadedComponent { get; set; }
    public bool MostlyLowMotion => _motionFrames >= 24 && _lowMotionFrames >= _motionFrames * 0.9;

    public RestorationProfile? Profiler { get; private set; }

    public RestorationProfile? BeginProfile() => Profiler = Profile ? new RestorationProfile() : null;

    internal static string[] FfmpegLog(RestorationMetrics? metrics) =>
        metrics?.Profiler is null ? ["-v", "error"] : ["-v", "info", "-benchmark_all", "-nostats"];

    internal static Task<string> Watch(Process process, RestorationMetrics? metrics, string stage, bool ffmpeg = false) =>
        metrics?.Profiler?.WatchAsync(process, stage, ffmpeg) ?? process.StandardError.ReadToEndAsync();

    public void ResetEncodeProgress()
    {
        OutputFrames = _firstFrames = 0;
        _firstOutput = _lastOutput = TimeSpan.Zero;
    }

    public void ObserveFrames(int frames)
    {
        if (frames <= OutputFrames) return;
        var now = _clock.Elapsed;
        if (_firstFrames == 0)
        {
            _firstFrames = frames;
            _firstOutput = now;
        }
        _lastOutput = now;
        OutputFrames = frames;
    }

    public void RecordRife(int originals, int cutRepeats)
    {
        RifeCutRepeats = cutRepeats;
        RifeEndRepeats = originals > 0 ? 1 : 0;
        RifeInterpolated = Math.Max(0, originals - RifeEndRepeats - cutRepeats);
    }

    public void ObserveRifeMotion(ReadOnlySpan<byte> bgr)
    {
        const int points = 256;
        var hasPrevious = _previousLuma is not null;
        var previous = _previousLuma ??= new byte[points];
        var pixels = bgr.Length / 3;
        var difference = 0;
        for (var point = 0; point < points; point++)
        {
            var offset = (int)((long)point * pixels / points) * 3;
            var luma = (19 * bgr[offset] + 183 * bgr[offset + 1] + 54 * bgr[offset + 2]) >> 8;
            difference += Math.Abs(luma - previous[point]);
            previous[point] = (byte)luma;
        }
        if (!hasPrevious) return;
        _motionFrames++;
        if (difference <= points * 2) _lowMotionFrames++;
    }

    public void Complete(double duration)
    {
        Profiler?.Complete();
        Total = _clock.Elapsed;
        OutputDuration = duration;
    }

    public RestorationSampleTiming? SampleTiming()
    {
        var measured = (_lastOutput - _firstOutput).TotalSeconds;
        var measuredFrames = OutputFrames - _firstFrames;
        if (DownloadedComponent || OutputDuration < 8 || measured < 0.1 || measuredFrames < 12 || OutputFps <= 0 ||
            measuredFrames < OutputFrames * 0.4)
            return null;

        return new(_firstOutput.TotalSeconds, measured / measuredFrames, OutputFps,
            Math.Max(0, (Total - _lastOutput).TotalSeconds));
    }
}

internal readonly record struct RestorationSampleTiming(double StartupSeconds, double SecondsPerFrame, double OutputFps, double FinishSeconds)
{
    public double ProcessingSeconds(double sourceSeconds) => SecondsPerFrame * OutputFps * sourceSeconds;
}

internal sealed class RestorationSampleEstimates
{
    private RestorationRequest? _settings;
    private string? _backend;
    private readonly Dictionary<double, RestorationSampleTiming> _samples = new();

    public string? Add(RestorationRequest request, string backend, RestorationSampleTiming timing, double sourceSeconds)
    {
        if (request.SampleStart is not { } start || sourceSeconds <= 20) return null;
        var settings = request with { SampleStart = null };
        if (settings != _settings || backend != _backend)
        {
            _settings = settings;
            _backend = backend;
            _samples.Clear();
        }
        _samples[start] = timing;
        var fastest = _samples.Values.Min(value => value.ProcessingSeconds(sourceSeconds));
        var slowest = _samples.Values.Max(value => value.ProcessingSeconds(sourceSeconds));
        var estimate = _samples.Count > 1 && FormatRunTime(fastest) != FormatRunTime(slowest)
            ? $"{FormatRunTime(fastest)}–{FormatRunTime(slowest)} at sampled rates"
            : $"~{FormatRunTime(slowest)} at the {(_samples.Count == 1 ? "sample rate" : "sampled rates")}";
        var overhead = _samples.Values.Average(value => value.StartupSeconds + value.FinishSeconds);
        return $" Full file processing {estimate}. Startup and finish ~{FormatRunTime(overhead)}.";
    }

    private static string FormatRunTime(double seconds) => seconds switch
    {
        >= 3600 => $"{seconds / 3600:0.#} h",
        >= 60 => $"{seconds / 60:0.#} min",
        _ => $"{Math.Max(1, Math.Round(seconds)):0} s"
    };
}
