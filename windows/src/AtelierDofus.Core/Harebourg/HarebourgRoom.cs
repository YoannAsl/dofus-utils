namespace AtelierDofus.Core.Harebourg;

public readonly record struct RoomCell(int Column, int Row);

public enum Ground
{
    Outside,
    Floor,
    Wall,
    Hole,
}

public static class HarebourgRoom
{
    private static readonly (int First, int Last)[] Rows =
    [
        (8, 11), (6, 13), (4, 15), (3, 16), (2, 17), (2, 17), (1, 18), (1, 18), (0, 19), (0, 19),
        (0, 19), (0, 19), (1, 18), (1, 18), (2, 17), (2, 17), (3, 16), (4, 15), (6, 13), (8, 11),
    ];

    private static readonly HashSet<RoomCell> Walls =
    [
        new(0, 8), new(1, 8), new(0, 9), new(1, 9),
        new(11, 4), new(12, 4), new(11, 5), new(12, 5),
        new(9, 9), new(10, 9), new(9, 10), new(10, 10),
        new(5, 14), new(6, 14), new(7, 14), new(5, 15), new(6, 15), new(7, 15),
        new(18, 6), new(14, 16),
    ];

    private static readonly HashSet<RoomCell> Holes = [new(2, 8), new(11, 3), new(11, 6), new(12, 6), new(8, 14), new(8, 15), new(14, 15)];

    public static IReadOnlyList<RoomCell> Cells { get; } =
        [.. Rows.SelectMany((row, number) => Enumerable.Range(row.First, row.Last - row.First + 1).Select(column => new RoomCell(column, number)))];

    public static Ground GroundAt(RoomCell cell) =>
        cell.Row < 0 || cell.Row >= Rows.Length || cell.Column < Rows[cell.Row].First || cell.Column > Rows[cell.Row].Last ? Ground.Outside
        : Walls.Contains(cell) ? Ground.Wall
        : Holes.Contains(cell) ? Ground.Hole
        : Ground.Floor;
}
