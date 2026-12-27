using System.Runtime.InteropServices;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.MultiAccount;

namespace AtelierDofus.App.Platform;

public sealed class GameWindows(ClickModeLog log) : IGameWindows
{
    private const int SmallestWidth = 800;
    private const int SmallestHeight = 500;
    private const int LongestTitle = 512;

    private readonly WindowChange change = new(new WindowStack(), log);

    public nint Front => NativeMethods.GetForegroundWindow();

    public IReadOnlyList<GameWindow> Open() =>
        [.. TopLevelWindows().Where(IsClient).Select(window => new GameWindow(window, TitleOf(window))).Where(window => window.Title.Length > 0 && BelongsToDofus(window.Handle))];

    public nint GameAreaAt(int x, int y)
    {
        var window = NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(new() { X = x, Y = y }), NativeMethods.GetRoot);
        return window != 0 && DofusWindow.ClientAreaOf(window).Contains(x, y) ? window : 0;
    }

    public bool BringForward(nint window)
    {
        if (NativeMethods.IsIconic(window)) NativeMethods.ShowWindowAsync(window, NativeMethods.ShowRestore);
        return change.BringForward(window);
    }

    public bool WaitForFront(nint window) => change.WaitForFront(window);

    public bool Show(nint window, IReadOnlyList<nint> games, int x, int y) => change.Show(window, games, x, y);

    internal static bool IsCoveredByAnother(nint window, PixelRect area) =>
        TopLevelWindows().TakeWhile(above => above != window).Any(above => IsClient(above) && !NativeMethods.IsIconic(above) && DofusWindow.ClientAreaOf(above).Intersects(area) && BelongsToDofus(above));

    internal static bool IsClientSize(int width, int height) => width >= SmallestWidth && height >= SmallestHeight;

    private static bool IsClient(nint window)
    {
        if (!NativeMethods.IsWindowVisible(window) || NativeMethods.GetWindow(window, NativeMethods.GetOwner) != 0) return false;
        if ((NativeMethods.GetWindowLongPtr(window, NativeMethods.GwlExStyle) & NativeMethods.WsExToolWindow) != 0) return false;
        return SizeOf(window) is var (width, height) && IsClientSize(width, height);
    }

    private static (int Width, int Height) SizeOf(nint window)
    {
        NativeMethods.Rect bounds;
        if (NativeMethods.IsIconic(window))
        {
            var placement = new NativeMethods.WindowPlacement { Length = (uint)Marshal.SizeOf<NativeMethods.WindowPlacement>() };
            if (!NativeMethods.GetWindowPlacement(window, ref placement)) return default;
            bounds = placement.NormalPosition;
        }
        else if (!NativeMethods.GetWindowRect(window, out bounds)) return default;
        return (bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
    }

    private static bool BelongsToDofus(nint window)
    {
        NativeMethods.GetWindowThreadProcessId(window, out var processId);
        return DofusWindow.RunsDofus(processId) == true;
    }

    internal static unsafe string TitleOf(nint window)
    {
        var text = stackalloc char[LongestTitle];
        return new(text, 0, NativeMethods.GetWindowText(window, text, LongestTitle));
    }

    internal static unsafe List<nint> TopLevelWindows()
    {
        var found = new List<nint>();
        var handle = GCHandle.Alloc(found);
        try
        {
            NativeMethods.EnumWindows(&Collect, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }
        return found;
    }

    [UnmanagedCallersOnly]
    private static int Collect(nint window, nint data)
    {
        ((List<nint>)GCHandle.FromIntPtr(data).Target!).Add(window);
        return 1;
    }
}
