using AtelierDofus.App.Platform;
using AtelierDofus.Core.MultiAccount;

namespace AtelierDofus.Tests;

public sealed class WindowChangeTests : IDisposable
{
    private const int Before = 1;
    private const int Wanted = 2;

    private readonly TemporaryData data = new();
    private readonly MadeUpForeground foreground = new();
    private readonly WindowChange change;

    public WindowChangeTests() => change = new(foreground, new(data.Directory.ClickModeLogFile, TimeProvider.System));

    public void Dispose() => data.Dispose();

    [Fact]
    public void An_accepted_call_is_not_repeated()
    {
        foreground.AcceptsCall = true;
        Assert.True(change.BringForward(Wanted));
        Assert.False(foreground.SharedInput);
    }

    [Fact]
    public void A_window_that_comes_a_little_late_is_not_a_refusal()
    {
        foreground.AcceptsCall = true;
        foreground.Delay = WindowChange.LongestWait - 1;
        Assert.True(change.BringForward(Wanted));
        Assert.False(foreground.SharedInput);
    }

    [Theory]
    [InlineData(SharedInputResult.Asked)]
    [InlineData(SharedInputResult.TookTooLong)]
    public void A_refused_call_is_tried_again_with_shared_input(SharedInputResult result)
    {
        foreground.Shared = result;
        foreground.AcceptsShared = true;
        foreground.Delay = 3;
        Assert.Equal((true, (nint)Wanted), (change.BringForward(Wanted), foreground.Front));
    }

    [Theory]
    [InlineData(SharedInputResult.Asked)]
    [InlineData(SharedInputResult.NotShared)]
    [InlineData(SharedInputResult.TookTooLong)]
    public void Two_refusals_are_reported_after_a_limited_wait(SharedInputResult result)
    {
        foreground.Shared = result;
        Assert.False(change.BringForward(Wanted));
        Assert.InRange(foreground.Waits, 0, 2 * WindowChange.LongestWait);
    }

    [Theory]
    [InlineData(Before)]
    [InlineData(Wanted)]
    public void Input_is_not_shared_when_a_window_does_not_respond(int hung)
    {
        foreground.Hung = hung;
        foreground.AcceptsShared = true;
        Assert.False(change.BringForward(Wanted));
        Assert.False(foreground.SharedInput);
    }

    [Fact]
    public void Input_is_shared_with_a_real_thread_only_during_the_action()
    {
        using var ready = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        uint other = 0;
        var thread = new Thread(() =>
        {
            NativeMethods.PeekMessage(out _, 0, 0, 0, NativeMethods.LeaveInQueue);
            other = NativeMethods.GetCurrentThreadId();
            ready.Set();
            done.Wait();
        });
        thread.Start();
        ready.Wait();
        try
        {
            WindowsThread.Run(() =>
            {
                var ran = false;
                Assert.True(Foreground.WhileSharingInputWith(other, () => ran = true));
                Assert.True(ran);
                Assert.Throws<InvalidOperationException>(() => Foreground.WhileSharingInputWith(other, () => throw new InvalidOperationException()));
                Assert.False(NativeMethods.AttachThreadInput(NativeMethods.GetCurrentThreadId(), other, false));
            });
        }
        finally
        {
            done.Set();
            thread.Join();
        }
    }

    private sealed class MadeUpForeground : IForeground
    {
        private nint coming = Before;

        public nint Front => Waits >= Delay ? coming : Before;
        public int Delay { get; set; }
        public int Waits { get; private set; }
        public nint Hung { get; set; }
        public bool AcceptsCall { get; set; }
        public bool AcceptsShared { get; set; }
        public SharedInputResult Shared { get; set; }
        public bool SharedInput { get; private set; }

        public bool IsHung(nint window) => window == Hung;

        public bool Ask(nint window)
        {
            if (AcceptsCall) coming = window;
            return AcceptsCall;
        }

        public SharedInputResult AskSharingInputWith(nint front, nint window)
        {
            SharedInput = true;
            if (AcceptsShared) coming = window;
            return Shared;
        }

        public void WaitABit() => Waits++;
    }
}
