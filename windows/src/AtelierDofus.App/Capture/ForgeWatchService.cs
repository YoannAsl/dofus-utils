using System.Diagnostics;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Smithmagic;

namespace AtelierDofus.App.Capture;

public enum ForgeStatus
{
    Connecting,
    Watching,
    NoWindow,
    NoForge,
    Failing,
}

public sealed record ForgeUpdate(ForgeStatus Status, ForgeReading? Reading = null);

public interface IForgeWatch : IDisposable
{
    void Start();

    void Stop();
}

public sealed class ForgeWatchService(IScreenTextReader reader, Func<ForgeUpdate, Task> onUpdate) : IForgeWatch
{
    private static readonly TimeSpan LookInterval = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(3);

    private CancellationTokenSource? running;

    public void Start()
    {
        Stop();
        running = new();
        var cancellation = running.Token;
        _ = Task.Run(() => WatchAsync(cancellation), cancellation);
    }

    public void Stop()
    {
        running?.Cancel();
        running = null;
    }

    public void Dispose() => Stop();

    private async Task WatchAsync(CancellationToken cancellation)
    {
        using var grabber = new ScreenGrabber();
        var watcher = new ForgeWatcher(reader);
        var last = ForgeStatus.Connecting;
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                var started = Stopwatch.GetTimestamp();
                var update = await LookAsync(watcher, grabber, cancellation);
                var hasFailed = update.Status == ForgeStatus.Failing;
                try
                {
                    if (update.Status != last || update.Reading is not null) await onUpdate(update);
                    last = update.Status;
                }
                catch (Exception error) when (error is not OperationCanceledException || !cancellation.IsCancellationRequested)
                {
                    Trace.TraceError($"Forgemagie : {error}");
                    hasFailed = true;
                }
                var pause = update.Status switch
                {
                    _ when hasFailed => PauseAfterFailure,
                    ForgeStatus.Watching => LookInterval,
                    _ => SearchInterval,
                } - Stopwatch.GetElapsedTime(started);
                if (pause > TimeSpan.Zero) await Task.Delay(pause, cancellation);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            grabber.Release();
            reader.ReleaseBuffers();
        }
    }

    private static async Task<ForgeUpdate> LookAsync(ForgeWatcher watcher, ScreenGrabber grabber, CancellationToken cancellation)
    {
        try
        {
            if (DofusWindow.InForeground() is not { } window) return new(ForgeStatus.NoWindow);
            var (sight, reading) = await watcher.ObserveAsync(grabber.Grab(window.ClientArea), cancellation);
            return new(sight == ForgeSight.NoForge ? ForgeStatus.NoForge : ForgeStatus.Watching, reading);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Trace.TraceError($"Forgemagie : {error}");
            return new(ForgeStatus.Failing);
        }
    }
}
