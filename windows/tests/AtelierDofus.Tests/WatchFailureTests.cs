using System.Windows.Threading;
using AtelierDofus.App.Capture;
using AtelierDofus.Core.Breeding;

namespace AtelierDofus.Tests;

public sealed class WatchFailureTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly Dispatcher dispatcher;

    public WatchFailureTests()
    {
        var started = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            started.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        { IsBackground = true };
        thread.Start();
        dispatcher = started.Task.Result;
    }

    public void Dispose() => dispatcher.InvokeShutdown();

    [Fact]
    public async Task Births_are_still_watched_after_the_page_failed()
    {
        var page = new FailingOnce();
        using var stop = new CancellationTokenSource();
        var watch = new BirthWatchService(new WrittenText(), dispatcher).WatchAsync(Task.CompletedTask, page, stop.Token);

        await page.Recovered.Task.WaitAsync(Patience);
        await stop.CancelAsync();
        await watch.WaitAsync(Patience);
    }

    [Fact]
    public async Task Births_are_watched_again_after_a_watch_that_failed()
    {
        var page = new FailingOnce { HasFailed = true };
        using var stop = new CancellationTokenSource();
        var watch = new BirthWatchService(new WrittenText(), dispatcher).WatchAsync(Task.FromException(new InvalidOperationException()), page, stop.Token);

        await page.Recovered.Task.WaitAsync(Patience);
        await stop.CancelAsync();
        await watch.WaitAsync(Patience);
    }

    [Fact]
    public async Task The_forge_is_still_watched_after_the_page_failed()
    {
        var page = new FailingOnce();
        using var watch = new ForgeWatchService(new WrittenText(), _ =>
        {
            page.Receive();
            return Task.CompletedTask;
        });
        watch.Start();
        await page.Recovered.Task.WaitAsync(Patience);
    }

    private sealed class FailingOnce : IBirthWatchListener
    {
        public TaskCompletionSource Recovered { get; } = new();
        public bool HasFailed { get; set; }

        public void Receive()
        {
            if (HasFailed) Recovered.TrySetResult();
            HasFailed = true;
            if (!Recovered.Task.IsCompleted) throw new InvalidOperationException("page");
        }

        public void ShowStatus(BirthWatchStatus status) => Receive();

        public void NoteBirth(BirthSighting birth)
        {
        }

        public void NotePaste(string text)
        {
        }

        public void Step(int direction)
        {
        }

        public void NoteDeafKeyboard()
        {
        }
    }
}
