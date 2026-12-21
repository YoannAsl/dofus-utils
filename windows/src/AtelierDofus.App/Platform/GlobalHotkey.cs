using System.Windows.Interop;

namespace AtelierDofus.App.Platform;

public enum CaptureShortcut
{
    None,
    CtrlF9,
    CtrlF10,
    CtrlF11,
    CtrlShiftF9,
}

public static class CaptureShortcuts
{
    public static string Label(this CaptureShortcut shortcut) => shortcut switch
    {
        CaptureShortcut.CtrlF9 => "Ctrl+F9",
        CaptureShortcut.CtrlF10 => "Ctrl+F10",
        CaptureShortcut.CtrlF11 => "Ctrl+F11",
        CaptureShortcut.CtrlShiftF9 => "Ctrl+Maj+F9",
        _ => "Aucun",
    };

    internal static (uint Modifiers, uint Key) Keys(this CaptureShortcut shortcut) => shortcut switch
    {
        CaptureShortcut.CtrlF10 => (NativeMethods.ModControl, 0x79),
        CaptureShortcut.CtrlF11 => (NativeMethods.ModControl, 0x7A),
        CaptureShortcut.CtrlShiftF9 => (NativeMethods.ModControl | NativeMethods.ModShift, 0x78),
        _ => (NativeMethods.ModControl, 0x78),
    };
}

public sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 1;
    private readonly HwndSource messages;
    private bool registered;

    public GlobalHotkey()
    {
        messages = new HwndSource(new HwndSourceParameters("AtelierDofus.Raccourci") { ParentWindow = NativeMethods.HwndMessageOnly });
        messages.AddHook(OnMessage);
    }

    public event Action? Pressed;

    public bool Use(CaptureShortcut shortcut)
    {
        Release();
        if (shortcut == CaptureShortcut.None) return true;
        var (modifiers, key) = shortcut.Keys();
        registered = NativeMethods.RegisterHotKey(messages.Handle, HotkeyId, modifiers | NativeMethods.ModNoRepeat, key);
        return registered;
    }

    public void Dispose()
    {
        Release();
        messages.Dispose();
    }

    private void Release()
    {
        if (registered) NativeMethods.UnregisterHotKey(messages.Handle, HotkeyId);
        registered = false;
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == NativeMethods.WmHotkey && wParam == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return 0;
    }
}
