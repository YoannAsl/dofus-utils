using AtelierDofus.Core.MultiAccount;

namespace AtelierDofus.App.Platform;

internal sealed class WindowStack : IWindowStack
{
    private const int Pause = 10;

    public nint Front => NativeMethods.GetForegroundWindow();

    public bool Ask(nint window) => NativeMethods.SetForegroundWindow(window);

    public bool IsMinimized(nint window) => NativeMethods.IsIconic(window);

    public bool IsTopmost(nint window) => (NativeMethods.GetWindowLongPtr(window, NativeMethods.GwlExStyle) & NativeMethods.WsExTopmost) != 0;

    public void RestoreWithoutActivating(nint window) => NativeMethods.ShowWindowAsync(window, NativeMethods.ShowNoActivate);

    public void PlaceWithoutActivating(nint window, StackPlace place) =>
        NativeMethods.SetWindowPos(window, place == StackPlace.Topmost ? NativeMethods.HwndTopmost : NativeMethods.HwndNotTopmost, 0, 0, 0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoMove | NativeMethods.SwpNoActivate | NativeMethods.SwpAsyncWindowPos);

    public IReadOnlyList<StackedWindow> FromTop(IReadOnlyList<nint> windows) =>
        [.. GameWindows.TopLevelWindows().Where(window => windows.Contains(window) && !NativeMethods.IsIconic(window)).Select(window => new StackedWindow(window, DofusWindow.ClientAreaOf(window)))];

    public void WaitABit() => Thread.Sleep(Pause);
}
