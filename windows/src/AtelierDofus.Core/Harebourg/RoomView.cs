using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Harebourg;

public readonly record struct RoomView(PixelRect GameArea)
{
    private const double MeasuredHeight = 1070;
    private const double MeasuredHalfCell = 46;
    private const double MeasuredTopCellFromMiddle = -22.2;
    private const double MeasuredTopCellFromTop = 88;

    private double Scale => GameArea.Height / MeasuredHeight;

    public double HalfWidth => MeasuredHalfCell * Scale;

    public double HalfHeight => HalfWidth / 2;

    public PixelRect Bounds
    {
        get
        {
            var centers = HarebourgRoom.Cells.Select(CenterOf).ToList();
            var left = (int)Math.Floor(centers.Min(center => center.X) - HalfWidth);
            var top = (int)Math.Floor(centers.Min(center => center.Y) - HalfHeight);
            var right = (int)Math.Ceiling(centers.Max(center => center.X) + HalfWidth);
            var bottom = (int)Math.Ceiling(centers.Max(center => center.Y) + HalfHeight);
            return new(left, top, right - left, bottom - top);
        }
    }

    private double OriginX => GameArea.X + GameArea.Width / 2.0 + MeasuredTopCellFromMiddle * Scale;

    private double OriginY => GameArea.Y + MeasuredTopCellFromTop * Scale;

    public (double X, double Y) CenterOf(RoomCell cell) =>
        (OriginX + (cell.Column - cell.Row) * HalfWidth, OriginY + (cell.Column + cell.Row) * HalfHeight);

    public RoomCell CellAt(double x, double y)
    {
        var across = (x - OriginX) / HalfWidth;
        var down = (y - OriginY) / HalfHeight;
        return new((int)Math.Floor((down + across) / 2 + 0.5), (int)Math.Floor((down - across) / 2 + 0.5));
    }
}
