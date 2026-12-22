using System.Globalization;

namespace AtelierDofus.Core.Text;

public static class TableOrder
{
    private static readonly StringComparer Words = French.Culture.CompareInfo.GetStringComparer(CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.NumericOrdering);

    public static IReadOnlyList<T> Sort<T>(IEnumerable<T> rows, Func<T, IComparable?> value, bool isDescending)
    {
        var emptyLast = rows.Select(row => (Row: row, Value: value(row))).OrderBy(entry => entry.Value is null);
        var sorted = isDescending ? emptyLast.ThenByDescending(entry => entry.Value, Comparer<IComparable?>.Create(Compare)) : emptyLast.ThenBy(entry => entry.Value, Comparer<IComparable?>.Create(Compare));
        return [.. sorted.Select(entry => entry.Row)];
    }

    private static int Compare(IComparable? left, IComparable? right) =>
        left is null || right is null ? 0 : left is string one && right is string other ? Words.Compare(one, other) : left.CompareTo(right);
}
