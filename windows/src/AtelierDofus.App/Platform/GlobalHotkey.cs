using System.Windows.Interop;

namespace AtelierDofus.App.Platform;

public sealed record Shortcut(string Label, uint Modifiers, uint Key);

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

    internal static Shortcut? Keys(this CaptureShortcut shortcut) => shortcut switch
    {
        CaptureShortcut.None => null,
        CaptureShortcut.CtrlF10 => new(shortcut.Label(), NativeMethods.ModControl, 0x79),
        CaptureShortcut.CtrlF11 => new(shortcut.Label(), NativeMethods.ModControl, 0x7A),
        CaptureShortcut.CtrlShiftF9 => new(shortcut.Label(), NativeMethods.ModControl | NativeMethods.ModShift, 0x78),
        _ => new(shortcut.Label(), NativeMethods.ModControl, 0x78),
    };
}

public sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 1;
    private readonly HwndSource messages;

    public GlobalHotkey()
    {
        messages = new HwndSource(new HwndSourceParameters("AtelierDofus.Raccourci") { ParentWindow = NativeMethods.HwndMessageOnly, WindowStyle = 0 });
        messages.AddHook(OnMessage);
    }

    internal static Func<nint, Shortcut, bool> Register { get; set; } = (window, shortcut) => NativeMethods.RegisterHotKey(window, HotkeyId, shortcut.Modifiers | NativeMethods.ModNoRepeat, shortcut.Key);

    public event Action? Pressed;

    public bool IsHeld { get; private set; }

    public bool Use(CaptureShortcut shortcut) => Use(shortcut.Keys());

    public bool Use(Shortcut? shortcut)
    {
        Release();
        if (shortcut is null) return true;
        IsHeld = Register(messages.Handle, shortcut);
        return IsHeld;
    }

    public void Dispose()
    {
        Release();
        messages.Dispose();
    }

    private void Release()
    {
        if (IsHeld) NativeMethods.UnregisterHotKey(messages.Handle, HotkeyId);
        IsHeld = false;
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
