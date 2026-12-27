namespace AtelierDofus.Core.MultiAccount;

public sealed record GameWindow(nint Handle, string Title);

public interface IGameWindows
{
    nint Front { get; }

    IReadOnlyList<GameWindow> Open();

    nint GameAreaAt(int x, int y);

    bool BringForward(nint window);

    bool WaitForFront(nint window);

    bool Show(nint window, IReadOnlyList<nint> games, int x, int y);
}
