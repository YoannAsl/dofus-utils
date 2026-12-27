using System.Diagnostics;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Inventories;

namespace AtelierDofus.App.Capture;

public interface IInventoryWatch : IDisposable
{
    void Start();

    void Stop();
}

public sealed class InventoryWatchService(IScreenTextReader reader, CharacterItemsArchive archive) : IInventoryWatch
{
    private static readonly TimeSpan LookInterval = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan IdleInterval = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan IdleBeforeReleasingMemory = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(30);

    private CancellationTokenSource? running;
    private Task lastWatch = Task.CompletedTask;

    public void Start()
    {
        if (running is not null) return;
        running = new();
        var (previous, cancellation) = (lastWatch, running.Token);
        lastWatch = Task.Run(() => WatchAsync(previous, cancellation));
    }

    public void Stop()
    {
        running?.Cancel();
        running = null;
    }

    public void Dispose()
    {
        Stop();
        lastWatch.Wait(PauseAfterFailure);
    }

    private async Task WatchAsync(Task previous, CancellationToken cancellation)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        using var grabber = new ScreenGrabber();
        var recorder = new CharacterItemsRecorder(new(reader), archive, SaveInterval);
        var lastLook = Stopwatch.GetTimestamp();
        var holdsMemory = false;
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                var started = Stopwatch.GetTimestamp();
                var pause = IdleInterval;
                try
                {
                    if (DofusWindow.InForeground() is { Character: { } character } window)
                    {
                        lastLook = started;
                        holdsMemory = true;
                        var frame = grabber.Grab(window.ClientArea);
                        if (DofusWindow.InForeground() == window && window.Character == character) await recorder.ObserveAsync(character, frame, DateTimeOffset.Now, cancellation);
                        if (recorder.SeesList) pause = LookInterval;
                    }
                    else
                    {
                        recorder.Leave();
                        if (holdsMemory && Stopwatch.GetElapsedTime(lastLook) > IdleBeforeReleasingMemory)
                        {
                            grabber.Release();
                            holdsMemory = false;
                        }
                    }
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    Trace.TraceError($"Objets des personnages : {error}");
                    pause = PauseAfterFailure;
                }
                pause -= Stopwatch.GetElapsedTime(started);
                if (pause > TimeSpan.Zero) await Task.Delay(pause, cancellation);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            recorder.Leave();
        }
    }
}
