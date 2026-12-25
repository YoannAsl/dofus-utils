namespace AtelierDofus.Core.MultiAccount;

public sealed class ClickRound
{
    private readonly HashSet<nint> clicked = [];
    private nint start;

    public int Clicks => clicked.Count;

    public (nint Next, bool IsOver) After(nint window, IReadOnlyList<nint> windows)
    {
        if (clicked.Count == 0) start = window;
        clicked.Add(window);
        var place = windows.ToList().IndexOf(window);
        for (var step = 1; step <= windows.Count; step++)
        {
            var next = windows[(place + step) % windows.Count];
            if (!clicked.Contains(next)) return (next, false);
        }
        return (windows.Contains(start) ? start : 0, true);
    }
}
