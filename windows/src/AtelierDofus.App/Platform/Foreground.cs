using System.Diagnostics;
using AtelierDofus.Core.MultiAccount;

namespace AtelierDofus.App.Platform;

internal sealed class Foreground : IForeground
{
    private const int Pause = 10;
    private static readonly TimeSpan LongestRequest = TimeSpan.FromMilliseconds(300);

    public nint Front => NativeMethods.GetForegroundWindow();

    public bool IsHung(nint window) => NativeMethods.IsHungAppWindow(window);

    public bool Ask(nint window) => NativeMethods.SetForegroundWindow(window);

    public void WaitABit() => Thread.Sleep(Pause);

    public SharedInputResult AskSharingInputWith(nint front, nint window)
    {
        var frontThread = NativeMethods.GetWindowThreadProcessId(front, out var process);
        if (frontThread == 0 || process == Environment.ProcessId) return SharedInputResult.NotShared;
        var wasShared = false;
        var request = new Thread(() => Volatile.Write(ref wasShared, WhileSharingInputWith(frontThread, () => NativeMethods.SetForegroundWindow(window)))) { IsBackground = true, Name = "Changement de fenêtre" };
        request.Start();
        var waited = Stopwatch.StartNew();
        while (request.IsAlive)
        {
            if (waited.Elapsed > LongestRequest) return SharedInputResult.TookTooLong;
            WaitABit();
        }
        return Volatile.Read(ref wasShared) ? SharedInputResult.Asked : SharedInputResult.NotShared;
    }

    internal static bool WhileSharingInputWith(uint otherThread, Action action)
    {
        NativeMethods.PeekMessage(out _, 0, 0, 0, NativeMethods.LeaveInQueue);
        var thread = NativeMethods.GetCurrentThreadId();
        if (!NativeMethods.AttachThreadInput(thread, otherThread, true)) return false;
        try
        {
            action();
        }
        finally
        {
            NativeMethods.AttachThreadInput(thread, otherThread, false);
        }
        return true;
    }
}
