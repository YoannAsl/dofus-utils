using System.Diagnostics;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.Capture;

public enum WatchStatus
{
    Off,
    WaitingForDofus,
    Watching,
    Failing,
}

public sealed class AuctionWatchService(IScreenTextReader reader, Func<PixelRect?> overlayOnScreen, Func<WatchEvent, PixelRect, Task> onEvent) : IDisposable
{
    private static readonly TimeSpan LookInterval = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan IdleInterval = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan IdleBeforeReleasingMemory = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(3);

    private CancellationTokenSource? running;
    private volatile WatchTargets targets;

    public event Action<WatchStatus>? StatusChanged;

    public WatchStatus Status { get; private set; }

    public void Watch(WatchTargets wanted)
    {
        targets = wanted;
        if (wanted == WatchTargets.None) Stop();
        else Start();
    }

    private void Start()
    {
        if (running is not null) return;
        running = new();
        var cancellation = running.Token;
        Report(WatchStatus.WaitingForDofus);
        _ = Task.Run(() => WatchAsync(cancellation), cancellation);
    }

    private void Stop()
    {
        if (running is null) return;
        running.Cancel();
        running = null;
        Report(WatchStatus.Off);
    }

    public void Dispose() => running?.Cancel();

    private async Task WatchAsync(CancellationToken cancellation)
    {
        using var grabber = new ScreenGrabber();
        var watcher = new AuctionWatcher(reader, targets: targets);
        nint watchedWindow = 0;
        var lastLook = Stopwatch.GetTimestamp();
        var holdsMemory = false;
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                if (DofusWindow.InForeground() is not { } window)
                {
                    Report(WatchStatus.WaitingForDofus, cancellation);
                    if (holdsMemory && Stopwatch.GetElapsedTime(lastLook) > IdleBeforeReleasingMemory)
                    {
                        ReleaseMemory(grabber);
                        holdsMemory = false;
                    }
                    await Task.Delay(IdleInterval, cancellation);
                    continue;
                }

                if (window.Handle != watchedWindow || watcher.Targets != targets)
                {
                    watchedWindow = window.Handle;
                    watcher = new(reader, targets: targets);
                    await onEvent(new WatchEvent.PopupClosed(), window.ClientArea);
                    await onEvent(new WatchEvent.HuntClosed(), window.ClientArea);
                }

                var started = lastLook = Stopwatch.GetTimestamp();
                holdsMemory = true;
                try
                {
                    var frame = grabber.Grab(window.ClientArea);
                    var overlay = overlayOnScreen()?.Offset(-window.ClientArea.X, -window.ClientArea.Y);
                    if (await watcher.ObserveAsync(frame, overlay, cancellation) is { } seen) await onEvent(seen, window.ClientArea);
                    Report(WatchStatus.Watching, cancellation);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    Trace.TraceError($"Surveillance : {error}");
                    Report(WatchStatus.Failing, cancellation);
                    await Task.Delay(PauseAfterFailure, cancellation);
                }

                var rest = LookInterval - Stopwatch.GetElapsedTime(started);
                if (rest > TimeSpan.Zero) await Task.Delay(rest, cancellation);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            ReleaseMemory(grabber);
        }
    }

    private void ReleaseMemory(ScreenGrabber grabber)
    {
        grabber.Release();
        reader.ReleaseBuffers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private void Report(WatchStatus status, CancellationToken cancellation)
    {
        if (!cancellation.IsCancellationRequested) Report(status);
    }

    private void Report(WatchStatus status)
    {
        if (Status == status) return;
        Status = status;
        StatusChanged?.Invoke(status);
    }
}
