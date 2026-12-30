using System.Windows.Input;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.Views;

public partial class HarebourgPanel : GameLayer
{
    private PixelRect gameArea;
    private (double X, double Y) shareOfFreeSpace = (0.004, 0.52);
    private NativeMethods.Point grabbedAt;

    public HarebourgPanel() : base(letsClicksThrough: false) => InitializeComponent();

    public void PlaceIn(PixelRect area)
    {
        gameArea = area;
        if (!IsVisible)
        {
            MoveTo(area.X, area.Y);
            Show();
        }
        UpdateLayout();
        Place();
    }

    private void Place()
    {
        var (width, height) = FreeSpace();
        MoveTo(gameArea.X + (int)(shareOfFreeSpace.X * width), gameArea.Y + (int)(shareOfFreeSpace.Y * height));
    }

    private (double Width, double Height) FreeSpace()
    {
        var scale = NativeMethods.GetDpiForWindow(Handle) / 96.0;
        return (Math.Max(1, gameArea.Width - ActualWidth * scale), Math.Max(1, gameArea.Height - ActualHeight * scale));
    }

    private void OnGrab(object sender, MouseButtonEventArgs e)
    {
        if (NativeMethods.GetCursorPos(out grabbedAt)) Handhold.CaptureMouse();
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (!Handhold.IsMouseCaptured || !NativeMethods.GetCursorPos(out var pointer)) return;
        var (width, height) = FreeSpace();
        shareOfFreeSpace = (Math.Clamp(shareOfFreeSpace.X + (pointer.X - grabbedAt.X) / width, 0, 1), Math.Clamp(shareOfFreeSpace.Y + (pointer.Y - grabbedAt.Y) / height, 0, 1));
        grabbedAt = pointer;
        Place();
    }

    private void OnDrop(object sender, MouseButtonEventArgs e) => Handhold.ReleaseMouseCapture();
}
