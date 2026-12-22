using System.Runtime.InteropServices;

namespace AtelierDofus.App.Platform;

public enum GameKey
{
    Paste,
    NextName,
    PreviousName,
}

public sealed class GameKeyboard(Action<GameKey> onPressed) : IDisposable
{
    private const int KeyShift = 0x10;
    private const int KeyControl = 0x11;
    private const int KeyAlt = 0x12;
    private const int KeyV = 0x56;
    private const int KeyF8 = 0x77;

    private uint threadId;

    public static GameKey? ActionOf(int key, bool control, bool shift, bool alt) => (key, control, shift, alt) switch
    {
        (KeyV, true, false, false) => GameKey.Paste,
        (KeyF8, false, false, false) => GameKey.NextName,
        (KeyF8, false, true, false) => GameKey.PreviousName,
        _ => null,
    };

    public bool Start()
    {
        if (threadId != 0) return true;
        using var ready = new ManualResetEventSlim();
        new Thread(() => Listen(ready)) { IsBackground = true, Name = "Touches de Dofus" }.Start();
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
        var held = new HashSet<int>();
        NativeMethods.HookProcedure procedure = (code, message, data) =>
        {
            if (code == 0) Note(held, (int)message, Marshal.ReadInt32(data));
            return NativeMethods.CallNextHookEx(0, code, message, data);
        };
        var hook = NativeMethods.SetWindowsHookEx(NativeMethods.WhKeyboardLowLevel, Marshal.GetFunctionPointerForDelegate(procedure), NativeMethods.GetModuleHandle(null), 0);
        if (hook != 0) threadId = NativeMethods.GetCurrentThreadId();
        ready.Set();
        if (hook == 0) return;
        while (NativeMethods.GetMessage(out _, 0, 0, 0) > 0)
        {
        }
        NativeMethods.UnhookWindowsHookEx(hook);
        GC.KeepAlive(procedure);
    }

    private void Note(HashSet<int> held, int message, int key)
    {
        if (key is not (KeyV or KeyF8)) return;
        if (message is NativeMethods.WmKeyUp or NativeMethods.WmSysKeyUp) held.Remove(key);
        if (message is not (NativeMethods.WmKeyDown or NativeMethods.WmSysKeyDown) || !held.Add(key)) return;
        if (ActionOf(key, IsDown(KeyControl), IsDown(KeyShift), IsDown(KeyAlt)) is { } action) Task.Run(() => onPressed(action));
    }

    private static bool IsDown(int key) => NativeMethods.GetAsyncKeyState(key) < 0;
}
