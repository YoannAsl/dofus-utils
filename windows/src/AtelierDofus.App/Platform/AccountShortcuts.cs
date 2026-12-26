namespace AtelierDofus.App.Platform;

public sealed class AccountShortcuts : IDisposable
{
    private const uint CtrlAlt = NativeMethods.ModControl | NativeMethods.ModAlt;

    private readonly Dictionary<Shortcut, GlobalHotkey> hotkeys = [];
    private readonly HashSet<Shortcut> taken = [];

    public static Shortcut Next { get; } = new("Ctrl+Alt+D", CtrlAlt, 0x44);
    public static Shortcut Previous { get; } = new("Ctrl+Alt+Maj+D", CtrlAlt | NativeMethods.ModShift, 0x44);
    public static Shortcut ClickMode { get; } = new("Ctrl+Alt+C", CtrlAlt, 0x43);
    public static IReadOnlyList<Shortcut> Direct { get; } = [.. Enumerable.Range(1, 4).Select(digit => new Shortcut($"Ctrl+Alt+{digit}", CtrlAlt, 0x30 + (uint)digit))];

    private static IReadOnlyList<Shortcut> All { get; } = [Next, Previous, ClickMode, .. Direct];

    public event Action<Shortcut>? Pressed;

    public bool IsTaken(Shortcut shortcut) => taken.Contains(shortcut);

    public static IReadOnlyList<Shortcut> Wanted(bool isOn, bool isGameInFront) => (isOn, isGameInFront) switch
    {
        (false, _) => [],
        (true, false) => [Next, Previous, ClickMode],
        (true, true) => All,
    };

    public string? RemedyFor(params IEnumerable<Shortcut> shortcuts) => shortcuts.Count(IsTaken) switch
    {
        0 => null,
        1 => "Ferme l’autre application qui utilise ce raccourci, par exemple un script AutoHotkey.",
        _ => "Ferme l’autre application qui utilise ces raccourcis, par exemple un script AutoHotkey.",
    };

    public void Hold(bool isOn, bool isGameInFront)
    {
        if (!isOn) taken.Clear();
        var wanted = Wanted(isOn, isGameInFront);
        foreach (var shortcut in All)
        {
            var hotkey = HotkeyFor(shortcut);
            if (!wanted.Contains(shortcut)) hotkey.Use(null);
            else if (hotkey.IsHeld || hotkey.Use(shortcut)) taken.Remove(shortcut);
            else taken.Add(shortcut);
        }
    }

    public void Dispose()
    {
        foreach (var hotkey in hotkeys.Values) hotkey.Dispose();
    }

    private GlobalHotkey HotkeyFor(Shortcut shortcut)
    {
        if (hotkeys.TryGetValue(shortcut, out var known)) return known;
        var hotkey = hotkeys[shortcut] = new();
        hotkey.Pressed += () => Pressed?.Invoke(shortcut);
        return hotkey;
    }
}
