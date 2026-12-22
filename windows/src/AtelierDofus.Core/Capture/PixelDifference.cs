using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Capture;

public static class PixelDifference
{
    private const int VisibleDifference = 48;
    private const int PixelsInTheSmallestDigitChange = 4;

    public static bool IsVisible(uint before, uint after)
    {
        if (before == after) return false;
        var blue = Math.Abs((int)(before & 0xFF) - (int)(after & 0xFF));
        var green = Math.Abs((int)(before >> 8 & 0xFF) - (int)(after >> 8 & 0xFF));
        var red = Math.Abs((int)(before >> 16 & 0xFF) - (int)(after >> 16 & 0xFF));
        return blue + green + red > VisibleDifference;
    }

    public static bool ShowsNewContent(PixelImage before, PixelImage frame, PixelRect region)
    {
        if (before.Width != region.Width || before.Height != region.Height) return true;
        var changed = 0;
        for (var y = 0; y < region.Height; y++)
        {
            var old = before.Row(y);
            var current = frame.Row(region.Y + y).Slice(region.X, region.Width);
            if (old.SequenceEqual(current)) continue;
            for (var x = 0; x < old.Length; x++)
            {
                if (IsVisible(old[x], current[x]) && ++changed >= PixelsInTheSmallestDigitChange) return true;
            }
        }
        return false;
    }
}
