using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Ocr;

public enum SaleState
{
    Sold,
    Unsold,
}

public static class SaleBadge
{
    public const double End = 285;

    private const double Start = 213;
    private const double HalfHeight = 11;
    private const double ShortestLine = 48;
    private const double SmallestGap = 11;
    private const double LargestGap = 20;
    private const int RednessAboveTheRow = 45;

    public static SaleState? Read(PixelImage screen, SalesTable table, double height)
    {
        var half = HalfHeight * table.Scale;
        var wanted = PixelRect.FromEdges((int)table.Across(Start), (int)(height - half), (int)table.Across(End), (int)(height + half));
        var area = wanted.Intersect(screen.Bounds);
        if (area != wanted || area.IsEmpty) return null;
        var row = UsualColour(screen, area);
        if (IsEmpty(screen, area, row)) return SaleState.Sold;
        return ShowsRedFrame(screen, area, row, table.Scale) ? SaleState.Unsold : null;
    }

    private static bool IsEmpty(PixelImage screen, PixelRect area, uint row)
    {
        for (var y = area.Y; y < area.Bottom; y++)
        {
            foreach (var pixel in screen.Row(y).Slice(area.X, area.Width))
            {
                if (PixelDifference.IsVisible(row, pixel)) return false;
            }
        }
        return true;
    }

    private static bool ShowsRedFrame(PixelImage screen, PixelRect area, uint row, double scale)
    {
        var lines = Enumerable.Range(area.Y, area.Height).Where(y => LongestRedRun(screen.Row(y).Slice(area.X, area.Width), Redness(row)) >= ShortestLine * scale).ToList();
        return lines.Count > 0 && lines[^1] - lines[0] >= SmallestGap * scale && lines[^1] - lines[0] <= LargestGap * scale;
    }

    private static int LongestRedRun(ReadOnlySpan<uint> pixels, int rowRedness)
    {
        var (longest, current) = (0, 0);
        foreach (var pixel in pixels)
        {
            current = Redness(pixel) - rowRedness >= RednessAboveTheRow ? current + 1 : 0;
            longest = Math.Max(longest, current);
        }
        return longest;
    }

    private static uint UsualColour(PixelImage screen, PixelRect area)
    {
        var colours = new List<uint>(area.Width * area.Height);
        for (var y = area.Y; y < area.Bottom; y++) colours.AddRange(screen.Row(y).Slice(area.X, area.Width));
        colours.Sort((left, right) => Brightness(left).CompareTo(Brightness(right)));
        return colours[colours.Count / 2];
    }

    private static int Brightness(uint pixel) => PixelImage.Luminance(Red(pixel), Green(pixel), Blue(pixel));

    private static int Redness(uint pixel) => Red(pixel) - Math.Max(Green(pixel), Blue(pixel));

    private static int Red(uint pixel) => (int)(pixel >> 16 & 0xFF);

    private static int Green(uint pixel) => (int)(pixel >> 8 & 0xFF);

    private static int Blue(uint pixel) => (int)(pixel & 0xFF);
}
