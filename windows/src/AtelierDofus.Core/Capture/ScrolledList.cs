using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Core.Capture;

internal sealed class ScrolledList
{
    private const int RowsInCommon = 4;
    private const int DifferentRowsInCommon = 2;

    private List<ListedSale?> rows = [];
    private (long? Sold, long? Unsold, bool ShowsOnlySales) counters;

    public void Forget() => rows = [];

    public IReadOnlyList<ListedSale> Add(IReadOnlyList<ListedSale?> view, SalesHistoryReading reading)
    {
        var latest = (reading.Sold, reading.Unsold, reading.ShowsOnlySales);
        rows = latest == counters && Joined(view) is { } joined && !(joined.Count > reading.Sold + reading.Unsold) ? joined : [.. view];
        counters = latest;
        return [.. rows.OfType<ListedSale>()];
    }

    private List<ListedSale?>? Joined(IReadOnlyList<ListedSale?> view)
    {
        if (rows.Count == 0 || view.Count == 0) return null;
        var overlaps = Enumerable.Range(1 - view.Count, rows.Count + view.Count - 1).Select(shift => Overlap(view, shift)).Where(overlap => overlap.Different == 0).ToList();
        if (overlaps.Count == 0) return null;
        var best = overlaps.MaxBy(overlap => (overlap.Same, overlap.Rows));
        if (best.Same < RowsInCommon || best.Doubtful > 0 || best.Kinds < DifferentRowsInCommon) return null;
        var start = Math.Min(0, best.Shift);
        var end = Math.Max(rows.Count, best.Shift + view.Count);
        var joined = Enumerable.Range(start, end - start).Select(place => rows.ElementAtOrDefault(place) ?? view.ElementAtOrDefault(place - best.Shift)).ToList();
        return IsInDateOrder([.. joined.OfType<ListedSale>()]) ? joined : null;
    }

    private (int Shift, int Same, int Doubtful, int Different, int Kinds, int Rows) Overlap(IReadOnlyList<ListedSale?> view, int shift)
    {
        var same = new List<ListedSale>();
        var (doubtful, different, overlapping) = (0, 0, 0);
        for (var place = Math.Max(0, shift); place < Math.Min(rows.Count, shift + view.Count); place++)
        {
            overlapping++;
            if (rows[place] is not { } known || view[place - shift] is not { } seen) continue;
            if (known == seen) same.Add(seen);
            else if (MayBeSameRow(known, seen)) doubtful++;
            else different++;
        }
        return (shift, same.Count, doubtful, different, same.Distinct().Count(), overlapping);
    }

    private static bool MayBeSameRow(ListedSale one, ListedSale other) =>
        new[] { one.HasSameItemAs(other), one.ListedAt == other.ListedAt, one.Quantity == other.Quantity, one.Price == other.Price, one.State == other.State }.Count(isSame => !isSame) < 2;

    private static bool IsInDateOrder(List<ListedSale> sales)
    {
        var steps = sales.Zip(sales.Skip(1), (one, next) => string.CompareOrdinal(one.ListedAt, next.ListedAt)).ToList();
        return steps.TrueForAll(step => step >= 0) || steps.TrueForAll(step => step <= 0);
    }
}
