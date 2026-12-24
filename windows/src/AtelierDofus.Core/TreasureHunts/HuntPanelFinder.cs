using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.TreasureHunts;

public static class HuntPanelFinder
{
    private const int Red = 246, Green = 196, Blue = 67;
    private const int Tolerance = 30;
    private const int SmallestMarker = 4;
    private const int LargestMarker = 28;
    private const double UsualMarkerWidth = 8.5;
    private const int MostCandidates = 3;

    public static IReadOnlyList<(PixelRect Area, double Scale)> FindCandidates(PixelImage frame, PixelRect area)
    {
        var searched = area.Intersect(frame.Bounds);
        var visited = new HashSet<int>();
        var found = new List<(PixelRect, double)>();
        for (var y = searched.Y; y < searched.Bottom; y += 2)
        {
            var row = frame.Row(y);
            for (var x = searched.X; x < searched.Right; x++)
            {
                if (!IsMarkerColour(row[x]) || visited.Contains(y * frame.Width + x)) continue;
                if (MarkerAt(frame, x, y, visited) is not { } marker || !IsBesideWhiteText(frame, marker)) continue;
                var scale = marker.Width / UsualMarkerWidth;
                found.Add((PixelRect.FromEdges((int)(marker.X - 60 * scale), (int)(marker.Y - 75 * scale), (int)(marker.X + 280 * scale), (int)(marker.Y + 30 * scale)).Intersect(frame.Bounds), scale));
                if (found.Count == MostCandidates) return found;
            }
        }
        return found;
    }

    private static bool IsBesideWhiteText(PixelImage frame, PixelRect marker)
    {
        const int white = 200, dark = 115;
        var text = new PixelRect(marker.Right + marker.Width / 2, marker.Y, marker.Width * 5, marker.Height).Intersect(frame.Bounds);
        int bright = 0, behind = 0;
        for (var y = text.Y; y < text.Bottom; y++)
        {
            foreach (var pixel in frame.Row(y).Slice(text.X, text.Width))
            {
                var (red, green, blue) = ((int)(pixel >> 16 & 0xFF), (int)(pixel >> 8 & 0xFF), (int)(pixel & 0xFF));
                if (Math.Min(red, Math.Min(green, blue)) > white) bright++;
                else if (PixelImage.Luminance(red, green, blue) < dark) behind++;
            }
        }
        return bright * 12 > text.Area && behind * 3 > text.Area;
    }

    private static PixelRect? MarkerAt(PixelImage frame, int startX, int startY, HashSet<int> visited)
    {
        var (left, top, right, bottom) = (startX, startY, startX, startY);
        var frontier = new Stack<(int X, int Y)>();
        frontier.Push((startX, startY));
        visited.Add(startY * frame.Width + startX);
        var isTooLarge = false;
        while (frontier.TryPop(out var at))
        {
            (left, top, right, bottom) = (Math.Min(left, at.X), Math.Min(top, at.Y), Math.Max(right, at.X), Math.Max(bottom, at.Y));
            isTooLarge |= right - left > LargestMarker || bottom - top > LargestMarker * 1.5;
            for (var y = Math.Max(0, at.Y - 1); y <= Math.Min(frame.Height - 1, at.Y + 1); y++)
            {
                var row = frame.Row(y);
                for (var x = Math.Max(0, at.X - 1); x <= Math.Min(frame.Width - 1, at.X + 1); x++)
                {
                    if (IsMarkerColour(row[x]) && visited.Add(y * frame.Width + x)) frontier.Push((x, y));
                }
            }
        }
        var (width, height) = (right - left + 1, bottom - top + 1);
        if (isTooLarge || width < SmallestMarker || height < width || height > width * 1.7) return null;
        var hole = frame.Row(top + (int)(height * 0.4))[left + width / 2];
        return IsMarkerColour(hole) ? null : new(left, top, width, height);
    }

    private static bool IsMarkerColour(uint pixel) =>
        Math.Abs((int)(pixel >> 16 & 0xFF) - Red) <= Tolerance && Math.Abs((int)(pixel >> 8 & 0xFF) - Green) <= Tolerance && Math.Abs((int)(pixel & 0xFF) - Blue) <= Tolerance;
}
