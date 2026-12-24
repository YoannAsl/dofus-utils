using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.TreasureHunts;

public sealed record HuntIcon(double CenterY, HuntDirection? Direction);

public static class HuntArrow
{
    private const int Cells = 12;
    private const int SamplesPerCell = 4;
    private const int VisibleInk = 45;
    private const double LeastLikeness = 0.85;
    private const double LeadOverTheNextDirection = 0.15;
    private const double SmallestIcon = 6;
    private const double LargestIcon = 19;

    private static readonly (HuntDirection Direction, double[] Shape)[] Arrows =
    [
        (HuntDirection.Left, Draw((x, y) => IsInArrow(x, y))),
        (HuntDirection.Right, Draw((x, y) => IsInArrow(1 - x, y))),
        (HuntDirection.Up, Draw((x, y) => IsInArrow(y, x))),
        (HuntDirection.Down, Draw((x, y) => IsInArrow(1 - y, x))),
    ];

    public static IReadOnlyList<HuntIcon> FindIn(PixelImage frame, PixelRect column, double scale)
    {
        var pixels = new PanelPixels(frame, column);
        if (pixels.Area.IsEmpty) return [];
        bool IsInk(int x, int y) => pixels.LightAt(x, y) - pixels.Background > VisibleInk;
        var icons = new List<HuntIcon>();
        foreach (var (top, bottom) in PanelPixels.Runs(pixels.Area.Height, y => Enumerable.Range(0, pixels.Area.Width).Any(x => IsInk(x, y))))
        {
            if (bottom - top < SmallestIcon * scale) continue;
            var columns = PanelPixels.Runs(pixels.Area.Width, x => Enumerable.Range(top, bottom - top).Any(y => IsInk(x, y))).ToList();
            var isOneShape = columns.Count == 1 && bottom - top <= LargestIcon * scale;
            var direction = isOneShape ? DirectionOf(pixels, new(columns[0].Start, top, columns[0].End - columns[0].Start, bottom - top)) : null;
            icons.Add(new(pixels.Area.Y + (top + bottom) / 2.0, direction));
        }
        return icons;
    }

    private static HuntDirection? DirectionOf(PanelPixels pixels, PixelRect shape)
    {
        var brightest = Enumerable.Range(0, (int)shape.Area).Max(at => pixels.LightAt(shape.X + at % shape.Width, shape.Y + at / shape.Width));
        double InkAt(int x, int y) => Math.Clamp((pixels.LightAt(shape.X + x, shape.Y + y) - pixels.Background) / (double)(brightest - pixels.Background), 0, 1);
        var (left, right) = Trim(shape.Width, x => Enumerable.Range(0, shape.Height).Sum(y => InkAt(x, y)));
        var (top, bottom) = Trim(shape.Height, y => Enumerable.Range(0, shape.Width).Sum(x => InkAt(x, y)));
        var seen = Draw((x, y) => InkAt(Math.Min(shape.Width - 1, (int)(left + x * (right - left))), Math.Min(shape.Height - 1, (int)(top + y * (bottom - top)))));
        var ranked = Arrows.Select(arrow => (arrow.Direction, Likeness: Correlation(seen, arrow.Shape))).OrderByDescending(arrow => arrow.Likeness).ToList();
        return ranked[0].Likeness >= LeastLikeness && ranked[0].Likeness - ranked[1].Likeness >= LeadOverTheNextDirection ? ranked[0].Direction : null;
    }

    private static (double Start, double End) Trim(int length, Func<int, double> inkAt)
    {
        var first = Math.Clamp(inkAt(0), 0, 1);
        var last = Math.Clamp(inkAt(length - 1), 0, 1);
        return (1 - first, length - 1 + last);
    }

    private static bool IsInArrow(double x, double y)
    {
        const double endOfHead = 0.53, startOfShaft = 0.29;
        var fromAxis = Math.Abs(y - 0.5);
        return x <= endOfHead ? fromAxis <= x / endOfHead / 2 : fromAxis <= 0.5 - startOfShaft;
    }

    private static double[] Draw(Func<double, double, bool> isInk) => Draw((x, y) => isInk(x, y) ? 1.0 : 0);

    private static double[] Draw(Func<double, double, double> inkAt)
    {
        const int samples = Cells * SamplesPerCell;
        var shape = new double[Cells * Cells];
        for (var y = 0; y < samples; y++)
        {
            for (var x = 0; x < samples; x++) shape[y / SamplesPerCell * Cells + x / SamplesPerCell] += inkAt((x + 0.5) / samples, (y + 0.5) / samples) / (SamplesPerCell * SamplesPerCell);
        }
        return shape;
    }

    private static double Correlation(double[] left, double[] right)
    {
        var (leftMean, rightMean) = (left.Average(), right.Average());
        double both = 0, leftSpread = 0, rightSpread = 0;
        for (var cell = 0; cell < left.Length; cell++)
        {
            var (a, b) = (left[cell] - leftMean, right[cell] - rightMean);
            both += a * b;
            leftSpread += a * a;
            rightSpread += b * b;
        }
        return leftSpread * rightSpread == 0 ? 0 : both / Math.Sqrt(leftSpread * rightSpread);
    }
}
