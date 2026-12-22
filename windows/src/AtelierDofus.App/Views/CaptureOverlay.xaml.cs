using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Text;

namespace AtelierDofus.App.Views;

public partial class CaptureOverlay : Window
{
    private readonly DispatcherTimer expiry = new() { Interval = TimeSpan.FromSeconds(5) };
    private Action? undo;
    private volatile ShownPlace? shownAt;

    public CaptureOverlay()
    {
        InitializeComponent();
        expiry.Tick += (_, _) => Hide();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) shownAt = null;
        };
    }

    public PixelRect? BoundsOnScreen => shownAt?.Bounds;

    public void ShowSaved(SavedPrice saved, PixelRect gameArea, PixelRect popup, Action undoSave)
    {
        var before = saved.Previous is { } previous && previous != saved.Price ? $" (avant : {French.Price(previous)})" : "";
        Present(saved.Item.Name, $"{French.Price(saved.Price)} k/u enregistré{before}", gameArea, popup, undoSave);
    }

    public void ShowSales(string heading, string details, PixelRect gameArea, PixelRect window, Action? undoSave) => Present(heading, details, gameArea, window, undoSave);

    public void ShowMessage(string heading, string details, PixelRect gameArea, PixelRect? popup) => Present(heading, details, gameArea, popup, null);

    public new void Hide()
    {
        expiry.Stop();
        base.Hide();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowLongPtr(handle, NativeMethods.GwlExStyle,
            NativeMethods.GetWindowLongPtr(handle, NativeMethods.GwlExStyle) | NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow);
        HwndSource.FromHwnd(handle).AddHook(KeepGameFocused);
    }

    private static nint KeepGameFocused(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != NativeMethods.WmMouseActivate) return 0;
        handled = true;
        return NativeMethods.MaNoActivate;
    }

    private void Present(string heading, string details, PixelRect gameArea, PixelRect? popup, Action? undoSave)
    {
        undo = undoSave;
        Heading.Text = heading;
        Details.Text = details;
        UndoButton.Visibility = undoSave is null ? Visibility.Collapsed : Visibility.Visible;

        var handle = new WindowInteropHelper(this).EnsureHandle();
        NativeMethods.SetWindowPos(handle, NativeMethods.HwndTopmost, gameArea.X, gameArea.Y, 0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
        UpdateLayout();
        var scale = NativeMethods.GetDpiForWindow(handle) / 96.0;
        var content = (FrameworkElement)Content;
        content.Measure(new(Width, double.PositiveInfinity));
        var place = OverlayPlacement.Choose(gameArea, (int)Math.Ceiling(Width * scale), (int)Math.Ceiling(content.DesiredSize.Height * scale), popup);
        NativeMethods.SetWindowPos(handle, NativeMethods.HwndTopmost, place.X, place.Y, 0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
        shownAt = new(place);
        Show();
        expiry.Stop();
        expiry.Start();
    }

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        undo?.Invoke();
        Hide();
    }

    private sealed record ShownPlace(PixelRect Bounds);
}
