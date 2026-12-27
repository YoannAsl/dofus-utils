using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.Views;

public class GameLayer : Window
{
    private readonly bool letsClicksThrough;

    protected GameLayer(bool letsClicksThrough)
    {
        this.letsClicksThrough = letsClicksThrough;
        (WindowStyle, ResizeMode, AllowsTransparency, Background) = (WindowStyle.None, ResizeMode.NoResize, true, Brushes.Transparent);
        (Topmost, ShowActivated, ShowInTaskbar, Focusable, IsHitTestVisible) = (true, false, false, false, !letsClicksThrough);
        ThemeMode = ThemeMode.None;
    }

    public bool IsLeftOutOfCaptures { get; private set; }

    protected nint Handle => new WindowInteropHelper(this).EnsureHandle();

    protected void MoveTo(int x, int y) => Place(new(x, y, 0, 0), NativeMethods.SwpNoSize);

    protected void Cover(PixelRect area)
    {
        MoveTo(area.X, area.Y);
        Place(area, 0);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var clicks = letsClicksThrough ? NativeMethods.WsExTransparent : 0;
        NativeMethods.SetWindowLongPtr(Handle, NativeMethods.GwlExStyle,
            NativeMethods.GetWindowLongPtr(Handle, NativeMethods.GwlExStyle) | NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow | clicks);
        IsLeftOutOfCaptures = NativeMethods.SetWindowDisplayAffinity(Handle, NativeMethods.ExcludeFromCapture);
        HwndSource.FromHwnd(Handle).AddHook(KeepGameFocused);
    }

    private void Place(PixelRect area, uint option) =>
        NativeMethods.SetWindowPos(Handle, NativeMethods.HwndTopmost, area.X, area.Y, area.Width, area.Height, NativeMethods.SwpNoActivate | option);

    private static nint KeepGameFocused(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != NativeMethods.WmMouseActivate) return 0;
        handled = true;
        return NativeMethods.MaNoActivate;
    }
}
