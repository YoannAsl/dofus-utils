namespace AtelierDofus.Core.Items;

public sealed class NameDistance
{
    public const int Edit = 2;
    public const int Confusion = 1;
    public const int TooFar = int.MaxValue / 2;

    private static readonly string[] LookAlikes = ["iltfj", "ceo", "cgs"];

    private static readonly (string InRead, string InName)[] LookAlikeGroups =
        [("rn", "m"), ("m", "rn"), ("oe", "c"), ("c", "oe"), ("oe", "ae"), ("ae", "oe"), ("ii", "u"), ("u", "ii")];

    private static readonly bool[] Confusable = BuildConfusable();

    private readonly string read;
    private readonly (string InRead, string InName)[][] groupsEndingAt;

    public NameDistance(string read)
    {
        this.read = read;
        groupsEndingAt = [.. Enumerable.Range(0, read.Length + 1).Select(row => LookAlikeGroups.Where(group => read.AsSpan(0, row).EndsWith(group.InRead)).ToArray())];
    }

    public (int Whole, int Prefix) To(string name, int limit)
    {
        var width = name.Length + 1;
        Span<int> cells = width * 3 <= 768 ? stackalloc int[width * 3] : new int[width * 3];
        cells.Fill(TooFar);
        var current = cells[..width];
        var previous = cells.Slice(width, width);
        var beforePrevious = cells.Slice(width * 2, width);
        var reach = limit / Edit;
        for (var column = 0; column <= Math.Min(name.Length, reach); column++) current[column] = column * Edit;

        var lowestPrevious = 0;
        for (var row = 1; row <= read.Length; row++)
        {
            var recycled = beforePrevious;
            beforePrevious = previous;
            previous = current;
            current = recycled;

            var first = Math.Max(0, row - reach);
            var last = Math.Min(name.Length, row + reach);
            current[Math.Min(name.Length, Math.Max(0, first - 3))..Math.Min(width, last + 1)].Fill(TooFar);
            var letter = read[row - 1];
            var groups = groupsEndingAt[row];
            var lowest = TooFar;
            for (var column = first; column <= last; column++)
            {
                var best = previous[column] + Edit;
                if (column > 0)
                {
                    var actual = name[column - 1];
                    best = Math.Min(best, current[column - 1] + Edit);
                    best = Math.Min(best, previous[column - 1] + (letter == actual ? 0 : IsConfusable(letter, actual) ? Confusion : Edit));
                    if (EndsWithLigature(name, column)) best = Math.Min(best, Math.Min(previous[column - 2], current[column - 2]) + Edit);
                    foreach (var (inRead, inName) in groups)
                    {
                        if (column < inName.Length || !name.AsSpan(0, column).EndsWith(inName)) continue;
                        best = Math.Min(best, (inRead.Length == 1 ? previous : beforePrevious)[column - inName.Length] + Confusion);
                    }
                }
                current[column] = best;
                lowest = Math.Min(lowest, best);
            }
            if (lowest > limit && lowestPrevious > limit) return (TooFar, TooFar);
            lowestPrevious = lowest;
        }

        var prefix = TooFar;
        foreach (var cell in current[Math.Min(name.Length, Math.Max(0, read.Length - reach))..]) prefix = Math.Min(prefix, cell);
        var whole = Math.Abs(name.Length - read.Length) <= reach ? current[name.Length] : TooFar;
        return (whole <= limit ? whole : TooFar, prefix <= limit ? prefix : TooFar);
    }

    private static bool EndsWithLigature(string name, int column) => column > 1 && name[column - 1] == 'e' && name[column - 2] is ('o' or 'a');

    private static bool IsConfusable(char read, char actual) => read < 128 && actual < 128 && Confusable[read * 128 + actual];

    private static bool[] BuildConfusable()
    {
        var pairs = new bool[128 * 128];
        foreach (var group in LookAlikes)
        {
            foreach (var one in group)
            {
                foreach (var other in group) pairs[one * 128 + other] = one != other;
            }
        }
        return pairs;
    }
}
