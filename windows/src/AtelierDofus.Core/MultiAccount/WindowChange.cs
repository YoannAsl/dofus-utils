using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.MultiAccount;

public enum StackPlace
{
    Topmost,
    NotTopmost,
}

public sealed record StackedWindow(nint Handle, PixelRect Area);

public interface IWindowStack
{
    nint Front { get; }

    bool Ask(nint window);

    bool IsMinimized(nint window);

    bool IsTopmost(nint window);

    void RestoreWithoutActivating(nint window);

    void PlaceWithoutActivating(nint window, StackPlace place);

    IReadOnlyList<StackedWindow> FromTop(IReadOnlyList<nint> windows);

    void WaitABit();
}

public sealed class WindowChange(IWindowStack stack, ClickModeLog log)
{
    public const int LongestWait = 20;
    private const int LooksBeforeItIsSettled = 3;

    public bool WaitForFront(nint window) => Wait(LongestWait, () => stack.Front == window);

    public bool BringForward(nint window)
    {
        var before = stack.Front;
        if (before == window) return true;
        var isAccepted = stack.Ask(window) && Wait(LongestWait, () => stack.Front is var front && front != 0 && front != before);
        log.Note($"Appel normal : {(isAccepted ? "accepté" : "refusé")}");
        return isAccepted;
    }

    public bool Show(nint window, IReadOnlyList<nint> games, int x, int y)
    {
        if (stack.IsMinimized(window))
        {
            log.Note("Fenêtre réduite : affichée sans l’activer");
            stack.RestoreWithoutActivating(window);
        }
        else if (stack.Front != window && BringForward(window)) return true;
        return Raise(window, games, x, y);
    }

    private bool Raise(nint window, IReadOnlyList<nint> games, int x, int y)
    {
        var wasTopmost = stack.IsTopmost(window);
        try
        {
            stack.PlaceWithoutActivating(window, StackPlace.Topmost);
        }
        finally
        {
            if (!wasTopmost) stack.PlaceWithoutActivating(window, StackPlace.NotTopmost);
        }
        var goodLooks = 0;
        var isRaised = Wait(LongestWait, () =>
        {
            goodLooks = stack.IsTopmost(window) == wasTopmost && IsUncovered(window, stack.FromTop(games), x, y) ? goodLooks + 1 : 0;
            return goodLooks == LooksBeforeItIsSettled;
        });
        if (!wasTopmost && stack.IsTopmost(window)) stack.PlaceWithoutActivating(window, StackPlace.NotTopmost);
        log.Note($"Mise au-dessus : {(isRaised ? "acceptée" : "refusée")}");
        return isRaised;
    }

    private static bool IsUncovered(nint window, IReadOnlyList<StackedWindow> games, int x, int y)
    {
        if (games.FirstOrDefault(game => game.Handle == window) is not { } wanted) return false;
        var needed = wanted.Area.Contains(x, y) ? new(x, y, 1, 1) : wanted.Area;
        return !games.TakeWhile(game => game != wanted).Any(above => above.Area.Intersects(needed));
    }

    private bool Wait(int longest, Func<bool> isDone)
    {
        for (var wait = 0; wait < longest; wait++)
        {
            if (isDone()) return true;
            stack.WaitABit();
        }
        return isDone();
    }
}
