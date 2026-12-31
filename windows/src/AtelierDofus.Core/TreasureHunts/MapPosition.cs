namespace AtelierDofus.Core.TreasureHunts;

public enum HuntDirection
{
    Right = 0,
    Down = 2,
    Left = 4,
    Up = 6,
}

public readonly record struct MapPosition(int X, int Y)
{
    public string TravelCommand => $"/travel {X} {Y}";

    public override string ToString() => $"[{X},{Y}]";

    public int? MapsTo(MapPosition other, HuntDirection direction) => Way(other, direction) is ( > 0 and var along, 0) ? along : null;

    public bool IsMostlyTowards(MapPosition other, HuntDirection direction) => Way(other, direction) is ( > 0 and var along, var aside) && Math.Abs(aside) <= along;

    private (int Along, int Aside) Way(MapPosition other, HuntDirection direction) =>
        direction switch
        {
            HuntDirection.Right => (other.X - X, other.Y - Y),
            HuntDirection.Left => (X - other.X, other.Y - Y),
            HuntDirection.Down => (other.Y - Y, other.X - X),
            _ => (Y - other.Y, other.X - X),
        };
}
