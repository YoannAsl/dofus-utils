using System.Runtime.InteropServices;

namespace AtelierDofus.App.Platform;

public readonly record struct LeftButton(bool IsDown, bool IsInjected, int X, int Y);

public sealed class MouseClicks(Action<LeftButton> onLeftButton) : IDisposable
{
    private const uint Injected = 0x01 | 0x02;

    private uint threadId;

    public bool Start()
    {
        if (threadId != 0) return true;
        using var ready = new ManualResetEventSlim();
        new Thread(() => Listen(ready)) { IsBackground = true, Name = "Clics dans Dofus" }.Start();
        ready.Wait();
        return threadId != 0;
    }

    public void Stop()
    {
        if (threadId != 0) NativeMethods.PostThreadMessage(threadId, NativeMethods.WmQuit, 0, 0);
        threadId = 0;
    }

    public void Dispose() => Stop();

    private void Listen(ManualResetEventSlim ready)
    {
        NativeMethods.HookProcedure procedure = (code, message, data) =>
        {
            if (code == 0 && message is (NativeMethods.WmLeftButtonDown or NativeMethods.WmLeftButtonUp)) Note(message == NativeMethods.WmLeftButtonDown, Marshal.PtrToStructure<NativeMethods.MouseEvent>(data));
            return NativeMethods.CallNextHookEx(0, code, message, data);
        };
        var hook = NativeMethods.SetWindowsHookEx(NativeMethods.WhMouseLowLevel, Marshal.GetFunctionPointerForDelegate(procedure), NativeMethods.GetModuleHandle(null), 0);
        if (hook != 0) threadId = NativeMethods.GetCurrentThreadId();
        ready.Set();
        if (hook == 0) return;
        while (NativeMethods.GetMessage(out _, 0, 0, 0) > 0)
        {
        }
        NativeMethods.UnhookWindowsHookEx(hook);
        GC.KeepAlive(procedure);
    }

    private void Note(bool isDown, NativeMethods.MouseEvent click) =>
        onLeftButton(new(isDown, (click.Flags & Injected) != 0, click.Position.X, click.Position.Y));
}
