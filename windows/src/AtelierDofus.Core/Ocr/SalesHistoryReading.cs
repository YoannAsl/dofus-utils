using AtelierDofus.Core.Items;

namespace AtelierDofus.Core.Ocr;

public sealed record SalesLine(double Y, WrittenDate? Date, IReadOnlyList<string> Names, long? Quantity, IReadOnlyList<long> AmountsRead)
{
    public long? Amount { get; init; }

    public bool IsReadable => Date is not null && Names.Count > 0 && Quantity > 0 && Amount > 0;
}

public sealed record SalesHistoryReading(IReadOnlyList<SalesLine> Lines, long? Sold, long? Unsold, long? Total, bool ShowsOnlySales, bool MayHideLines)
{
    private const double SameLine = 10;
    private const int ReadingsNeeded = 2;
    private const int ReadingsNeededWithoutTotal = 3;
    private const int MostSums = 20_000;

    public bool HasCheckedAmounts { get; private init; }

    public bool IsComplete => HasCheckedAmounts && Unsold is not null && Lines.All(line => line.IsReadable);

    public static SalesHistoryReading Agreed(IReadOnlyList<SalesHistoryReading> readings) => Shared(readings, ReadingsNeeded);

    public static SalesHistoryReading Combined(IReadOnlyList<SalesHistoryReading> agreed) => Shared(agreed, 1).WithCheckedAmounts();

    private static SalesHistoryReading Shared(IReadOnlyList<SalesHistoryReading> readings, int needed)
    {
        var rows = new List<List<SalesLine>>();
        foreach (var line in readings.SelectMany(reading => reading.Lines).OrderBy(line => line.Y))
        {
            if (rows.Count > 0 && line.Y - rows[^1][0].Y < SameLine) rows[^1].Add(line);
            else rows.Add([line]);
        }
        return new(
            rows.ConvertAll(row => Shared(row, needed)),
            Shared(readings.Select(reading => reading.Sold), needed),
            Shared(readings.Select(reading => reading.Unsold), needed),
            Shared(readings.Select(reading => reading.Total), needed),
            readings.All(reading => reading.ShowsOnlySales),
            readings.Any(reading => reading.MayHideLines));
    }

    private static SalesLine Shared(List<SalesLine> row, int needed)
    {
        var names = row.Where(line => line.Names.Count > 0).ToList();
        return new(
            row[0].Y,
            Shared(row.Select(line => line.Date), needed),
            names.Count < needed ? [] : [.. names.SelectMany(line => line.Names).DistinctBy(ItemNameIndex.KeyOf)],
            Shared(row.Select(line => line.Quantity), needed),
            [.. row.SelectMany(line => line.AmountsRead)]);
    }

    private static T? Shared<T>(IEnumerable<T?> values, int needed) where T : struct
    {
        var read = values.OfType<T>().ToList();
        return read.Count >= needed && read.TrueForAll(value => value.Equals(read[0])) ? read[0] : null;
    }

    private SalesHistoryReading WithCheckedAmounts()
    {
        if (Total is not { } total) return this;
        if (AmountsAddingUpTo(total) is { } amounts) return this with { Lines = [.. Lines.Zip(amounts, (line, amount) => line with { Amount = amount })], HasCheckedAmounts = true };
        if (!MayHideLines) return this;
        var lines = Lines.Select(line => line with { Amount = Shared(line.AmountsRead.Select(amount => (long?)amount), ReadingsNeededWithoutTotal) }).ToList();
        return this with { Lines = lines, HasCheckedAmounts = lines.Sum(line => line.Amount ?? 0) < total };
    }

    private long[]? AmountsAddingUpTo(long total)
    {
        var sums = new Dictionary<long, (int Ways, long[] Amounts)> { [0] = (1, []) };
        foreach (var line in Lines)
        {
            var next = new Dictionary<long, (int Ways, long[] Amounts)>();
            foreach (var (sum, (ways, amounts)) in sums)
            {
                foreach (var amount in line.AmountsRead.Distinct())
                {
                    if (sum + amount > total) continue;
                    next[sum + amount] = next.TryGetValue(sum + amount, out var same) ? (same.Ways + ways, same.Amounts) : (ways, [.. amounts, amount]);
                }
            }
            if (next.Count > MostSums) return null;
            sums = next;
        }
        return sums.TryGetValue(total, out var found) && found.Ways == 1 ? found.Amounts : null;
    }
}
