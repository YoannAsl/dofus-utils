using System.Windows;
using System.Windows.Interop;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.Views;

public partial class ClickModeBanner : Window
{
    public ClickModeBanner() => InitializeComponent();

    public void ShowOver(PixelRect gameArea, string message)
    {
        Message.Text = message;
        var handle = new WindowInteropHelper(this).EnsureHandle();
        if (!IsVisible)
        {
            NativeMethods.SetWindowPos(handle, NativeMethods.HwndTopmost, gameArea.X, gameArea.Y, 0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
            Show();
        }
        UpdateLayout();
        var width = (int)Math.Ceiling(ActualWidth * NativeMethods.GetDpiForWindow(handle) / 96.0);
        NativeMethods.SetWindowPos(handle, NativeMethods.HwndTopmost, gameArea.X + (gameArea.Width - width) / 2, gameArea.Y, 0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowLongPtr(handle, NativeMethods.GwlExStyle,
            NativeMethods.GetWindowLongPtr(handle, NativeMethods.GwlExStyle) | NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow | NativeMethods.WsExTransparent);
    }
}
