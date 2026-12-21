namespace AtelierDofus.Core.Imaging;

public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public long Area => (long)Width * Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public static PixelRect FromEdges(int left, int top, int right, int bottom) => new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));

    public bool Intersects(PixelRect other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;

    public PixelRect Intersect(PixelRect other) =>
        FromEdges(Math.Max(X, other.X), Math.Max(Y, other.Y), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));

    public PixelRect Union(PixelRect other) =>
        FromEdges(Math.Min(X, other.X), Math.Min(Y, other.Y), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));

    public PixelRect Offset(int x, int y) => this with { X = X + x, Y = Y + y };

    public PixelRect Expand(int left, int top, int right, int bottom) => FromEdges(X - left, Y - top, Right + right, Bottom + bottom);

    public bool IsNearly(PixelRect other) => Math.Abs(X - other.X) < 24 && Math.Abs(Y - other.Y) < 24 && Math.Abs(Right - other.Right) < 24 && Math.Abs(Bottom - other.Bottom) < 24;

    public bool Contains(double x, double y) => x >= X && x < Right && y >= Y && y < Bottom;
}
