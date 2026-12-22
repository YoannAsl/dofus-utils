using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Capture;

public static class OverlayPlacement
{
    private const int Margin = 24;

    public static PixelRect Choose(PixelRect screenArea, int width, int height, PixelRect? popup)
    {
        var (left, right) = (screenArea.X + Margin, screenArea.Right - width - Margin);
        var (top, bottom) = (screenArea.Y + Margin, screenArea.Bottom - height - Margin);
        var center = screenArea.X + (screenArea.Width - width) / 2;
        PixelRect[] places = [new(center, top, width, height), new(right, top, width, height), new(left, top, width, height), new(right, bottom, width, height), new(left, bottom, width, height)];
        return popup is { } read ? places.Where(place => !place.Intersects(read)).Append(places[^1]).First() : places[0];
    }
}
