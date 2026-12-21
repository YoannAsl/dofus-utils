using System.Collections.ObjectModel;

namespace AtelierDofus.App.ViewModels;

public static class KeyedRows
{
    public static void Match<TRow, TValue, TKey>(ObservableCollection<TRow> rows, IReadOnlyList<TValue> values, Func<TRow, TKey> keyOfRow, Func<TValue, TKey> keyOf, Func<TValue, TRow> create, Action<TRow, TValue> update) where TKey : notnull
    {
        var wanted = values.Select(keyOf).ToHashSet();
        for (var index = rows.Count - 1; index >= 0; index--)
        {
            if (!wanted.Contains(keyOfRow(rows[index]))) rows.RemoveAt(index);
        }
        foreach (var (index, value) in values.Index())
        {
            var current = index;
            while (current < rows.Count && !keyOfRow(rows[current]).Equals(keyOf(value))) current++;
            if (current == rows.Count) rows.Insert(index, create(value));
            else
            {
                if (current != index) rows.Move(current, index);
                update(rows[index], value);
            }
        }
    }
}
