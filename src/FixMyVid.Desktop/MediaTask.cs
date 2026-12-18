using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace FixMyVid.Next;

/// <summary>One cooperative cancellation signal and progress stream per PowerShell job.</summary>
internal sealed class MediaTask
{
    private readonly string _signal = Path.Combine(Path.GetTempPath(), $"FixMyVid_{Guid.NewGuid():N}.signal");
    public void Cancel() => File.WriteAllText(_signal, "cancel");

    public async Task<T> RunAsync<T>(ProcessStartInfo request, Action<ConversionProgress> report,
        CancellationToken token = default, ProbeEntry[]? probes = null) where T : class
    {
        token.ThrowIfCancellationRequested();
        var status = _signal + ".json";
        request.ArgumentList.Add("-BridgeCancelSignalPath");
        request.ArgumentList.Add(_signal);
        request.ArgumentList.Add("-BridgeProgressPath");
        request.ArgumentList.Add(status);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        var monitor = MonitorAsync(timer, status, report);
        try
        {
            using var registration = token.Register(Cancel);
            return await MediaBridge.RunAsync<T>(request, probes);
        }
        catch (InvalidOperationException) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
        finally
        {
            timer.Dispose();
            try { await monitor; }
            finally
            {
                MediaBridge.TryDelete(_signal);
                MediaBridge.TryDelete(status);
            }
        }
    }

    private static async Task MonitorAsync(PeriodicTimer timer, string path, Action<ConversionProgress> report)
    {
        while (await timer.WaitForNextTickAsync())
        {
            if (!File.Exists(path)) continue;
            ConversionProgress? update;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                update = JsonSerializer.Deserialize<ConversionProgress>(stream);
            }
            // The producer may be replacing or writing the current snapshot.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { continue; }
            if (update is null || update.Index < 1 || update.Index > update.Total) continue;
            update.FilePercent = Math.Clamp(update.FilePercent, 0, 100);
            report(update);
        }
    }
}
