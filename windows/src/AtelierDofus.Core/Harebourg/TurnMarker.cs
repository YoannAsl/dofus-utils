using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Harebourg;

public static class TurnMarker
{
    private const int DarkestWhite = 170;
    private const int WidestWhite = 40;
    private const int GreenLead = 40;
    private const int FewestCorners = 2;
    private const double ReachInHalfCells = 0.03;

    private static readonly Corner[] Corners =
    [
        new([(-0.833, -0.109), (-0.702, -0.239), (-0.680, 0.065)], (-0.583, -0.065)),
        new([(0.776, -0.109), (0.667, -0.239), (0.646, 0.065)], (0.526, -0.065)),
        new([(-0.028, 0.665), (-0.224, 0.522), (0.167, 0.522)], (-0.028, 0.370)),
    ];

    private sealed record Corner((double X, double Y)[] Bracket, (double X, double Y) Tile);

    public static RoomCell? Find(PixelImage frame, int frameX, int frameY, RoomView view)
    {
        RoomCell? found = null;
        foreach (var cell in HarebourgRoom.Cells)
        {
            if (HarebourgRoom.GroundAt(cell) != Ground.Floor || CornersSeen(frame, frameX, frameY, view, cell) < FewestCorners) continue;
            if (found is not null) return null;
            found = cell;
        }
        return found;
    }

    public static int CornersSeen(PixelImage frame, int frameX, int frameY, RoomView view, RoomCell cell)
    {
        var (centerX, centerY) = view.CenterOf(cell);
        var reach = Math.Max(1, (int)Math.Round(view.HalfWidth * ReachInHalfCells));
        return Corners.Count(corner => Shows(corner.Tile, IsGreen) && corner.Bracket.All(point => Shows(point, IsWhite)));

        bool Shows((double X, double Y) point, Func<uint, bool> isWanted)
        {
            var x = (int)Math.Floor(centerX + point.X * view.HalfWidth) - frameX;
            var y = (int)Math.Floor(centerY + point.Y * view.HalfHeight) - frameY;
            for (var row = Math.Max(0, y - reach); row <= Math.Min(frame.Height - 1, y + reach); row++)
            {
                var pixels = frame.Row(row);
                for (var column = Math.Max(0, x - reach); column <= Math.Min(frame.Width - 1, x + reach); column++)
                {
                    if (isWanted(pixels[column])) return true;
                }
            }
            return false;
        }
    }

    private static bool IsWhite(uint pixel)
    {
        var (red, green, blue) = Channels(pixel);
        var darkest = Math.Min(red, Math.Min(green, blue));
        return darkest >= DarkestWhite && Math.Max(red, Math.Max(green, blue)) - darkest <= WidestWhite;
    }

    private static bool IsGreen(uint pixel)
    {
        var (red, green, blue) = Channels(pixel);
        return green >= red + GreenLead && green >= blue + GreenLead;
    }

    private static (int Red, int Green, int Blue) Channels(uint pixel) => ((int)(pixel >> 16 & 0xFF), (int)(pixel >> 8 & 0xFF), (int)(pixel & 0xFF));
}
