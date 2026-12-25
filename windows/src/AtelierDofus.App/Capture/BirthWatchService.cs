using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Capture;

namespace AtelierDofus.App.Capture;

public enum BirthWatchStatus
{
    Starting,
    Watching,
    NoWindow,
    Failing,
}

public interface IBirthWatchListener
{
    void ShowStatus(BirthWatchStatus status);

    void NoteBirth(BirthSighting birth);

    void NotePaste(string text);

    void Step(int direction);

    void NoteDeafKeyboard();
}

public interface IBirthWatch : IDisposable
{
    void Start(IBirthWatchListener listener);

    void Stop();
}

public sealed partial class BirthWatchService : IBirthWatch
{
    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan TimeForTheGameToPaste = TimeSpan.FromMilliseconds(300);

    private readonly IScreenTextReader reader;
    private readonly Dispatcher dispatcher;
    private readonly BirthWatcher watcher;
    private readonly GameKeyboard keyboard;
    private CancellationTokenSource? running;
    private Task lastWatch = Task.CompletedTask;
    private IBirthWatchListener? listener;

    public BirthWatchService(IScreenTextReader reader, Dispatcher dispatcher)
    {
        this.reader = reader;
        this.dispatcher = dispatcher;
        watcher = new(reader);
        keyboard = new(OnKey);
    }

    public void Start(IBirthWatchListener newListener)
    {
        Stop();
        listener = newListener;
        running = new();
        var (previous, cancellation) = (lastWatch, running.Token);
        lastWatch = Task.Run(() => WatchAsync(previous, newListener, cancellation));
        if (!keyboard.Start()) newListener.NoteDeafKeyboard();
    }

    public void Stop()
    {
        running?.Cancel();
        running = null;
        listener = null;
        keyboard.Stop();
    }

    public void Dispose() => Stop();

    private void OnKey(GameKey key)
    {
        var clipboard = NativeMethods.GetClipboardSequenceNumber();
        if (DofusWindow.InForeground() is null) return;
        dispatcher.InvokeAsync(() => key == GameKey.Paste ? ReportPasteAsync(clipboard) : StepAsync(key == GameKey.NextName ? 1 : -1));
    }

    private Task StepAsync(int direction)
    {
        listener?.Step(direction);
        return Task.CompletedTask;
    }

    private async Task ReportPasteAsync(uint clipboard)
    {
        await Task.Delay(TimeForTheGameToPaste);
        if (listener is null || NativeMethods.GetClipboardSequenceNumber() != clipboard) return;
        try
        {
            if (Clipboard.GetText().Trim() is var text && MountName().IsMatch(text)) listener.NotePaste(text);
        }
        catch (ExternalException error)
        {
            Trace.TraceWarning($"Naissances : {error.Message}");
        }
    }

    internal async Task WatchAsync(Task previous, IBirthWatchListener watching, CancellationToken cancellation)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        using var grabber = new ScreenGrabber();
        var last = BirthWatchStatus.Starting;
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                var started = Stopwatch.GetTimestamp();
                var (status, births) = await LookAsync(grabber, cancellation);
                var hasFailed = status == BirthWatchStatus.Failing;
                try
                {
                    if (status != last || births.Count > 0)
                    {
                        await dispatcher.InvokeAsync(() =>
                        {
                            watching.ShowStatus(status);
                            foreach (var birth in births) watching.NoteBirth(birth);
                        }, DispatcherPriority.Normal, cancellation);
                    }
                    last = status;
                }
                catch (Exception error) when (error is not OperationCanceledException || !cancellation.IsCancellationRequested)
                {
                    Trace.TraceError($"Naissances : {error}");
                    hasFailed = true;
                }
                var pause = (hasFailed ? PauseAfterFailure : LookInterval) - Stopwatch.GetElapsedTime(started);
                if (pause > TimeSpan.Zero) await Task.Delay(pause, cancellation);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            reader.ReleaseBuffers();
        }
    }

    private async Task<(BirthWatchStatus Status, IReadOnlyList<BirthSighting> Births)> LookAsync(ScreenGrabber grabber, CancellationToken cancellation)
    {
        try
        {
            if (DofusWindow.InForeground() is { } window) return (BirthWatchStatus.Watching, await watcher.ObserveAsync(grabber.Grab(window.ClientArea), cancellation));
            watcher.LoseSight();
            return (BirthWatchStatus.NoWindow, []);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Trace.TraceError($"Naissances : {error}");
            return (BirthWatchStatus.Failing, []);
        }
    }

    [GeneratedRegex(@"^[MF][A-Z]{12}\z")]
    private static partial Regex MountName();
}
