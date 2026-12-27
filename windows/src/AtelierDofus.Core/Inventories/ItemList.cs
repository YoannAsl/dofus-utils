namespace AtelierDofus.Core.Inventories;

public sealed record SeenItem(CellPicture Picture, int? Quantity, DateTimeOffset SeenAt);

public sealed class ItemList(ItemPlace place, int tab, IEnumerable<SeenItem> items)
{
    private const int SameIcon = 4;
    private const int Skip = 1;

    private readonly List<SeenItem> items = [.. items];

    public ItemPlace Place { get; } = place;
    public int Tab { get; } = tab;
    public IReadOnlyList<SeenItem> Items => items;

    public void Note(ItemListSight sight, DateTimeOffset now)
    {
        var lastSight = items.Count > 0 ? items.Max(item => item.SeenAt) : now;
        var isAlmostTheSameView = IsAlmostTheSameView(sight, items.FindAll(item => item.SeenAt == lastSight));
        bool MayBe(SeenItem item, CellPicture picture, int? quantity) =>
            (item.SeenAt < sight.OpenedAt || isAlmostTheSameView && item.SeenAt == lastSight || item.Quantity is null || quantity is null || item.Quantity == quantity) && item.Picture.ShowsSameIconAs(picture);
        if (sight.ShowsWholeTab) Replace(sight, now, MayBe);
        else Update(sight, now, MayBe);
    }

    private static bool IsAlmostTheSameView(ItemListSight sight, List<SeenItem> lastSeen)
    {
        var cells = sight.Cells.Where(cell => cell is { Picture.IsEmpty: false }).ToList();
        return cells.Count(cell => lastSeen.Exists(item => item.Quantity == cell!.Quantity && item.Picture.ShowsSameIconAs(cell.Picture))) * 4 >= cells.Count * 3;
    }

    private void Update(ItemListSight sight, DateTimeOffset now, Func<SeenItem, CellPicture, int?, bool> mayBe)
    {
        var updated = new HashSet<int>();
        foreach (var cell in sight.Cells)
        {
            if (cell is null || cell.Picture.IsEmpty) continue;
            var known = Enumerable.Range(0, items.Count)
                .Where(place => !updated.Contains(place) && mayBe(items[place], cell.Picture, cell.Quantity))
                .OrderByDescending(place => items[place].Quantity == cell.Quantity)
                .ThenBy(place => items[place].Picture.DifferenceFrom(cell.Picture))
                .FirstOrDefault(-1);
            if (known < 0) items.Add(ToItem(cell, now));
            else items[known] = ToItem(cell, now);
            updated.Add(known < 0 ? items.Count - 1 : known);
        }
    }

    private void Replace(ItemListSight sight, DateTimeOffset now, Func<SeenItem, CellPicture, int?, bool> mayBe)
    {
        var cells = sight.Cells;
        var pairs = Align(cells);
        var (first, end) = pairs.Count > 0 ? (pairs[0].Item, pairs[^1].Item + 1) : sight.StartsTheList ? (0, 0) : (items.Count, items.Count);
        var before = items[..first];
        var after = items[end..];

        var itemOf = pairs.ToDictionary(pair => pair.Cell, pair => pair.Item);
        var (seen, added) = (new List<SeenItem>(), new List<SeenItem>());
        var (nextItem, hidden) = (first, 0);
        foreach (var (place, cell) in cells.Index())
        {
            if (cell is null)
            {
                hidden++;
                continue;
            }
            if (itemOf.TryGetValue(place, out var matched))
            {
                seen.AddRange(items.Take(matched).Skip(nextItem).TakeLast(hidden));
                nextItem = matched + 1;
                hidden = 0;
            }
            if (cell.Picture.IsEmpty) continue;
            var item = ToItem(cell, now);
            if (!itemOf.ContainsKey(place)) added.Add(item);
            seen.Add(item);
        }
        foreach (var item in added)
        {
            if (!Forget(before, item)) Forget(after, item);
        }

        bool Forget(List<SeenItem> among, SeenItem moved)
        {
            var place = among.FindIndex(item => mayBe(item, moved.Picture, moved.Quantity));
            if (place >= 0) among.RemoveAt(place);
            return place >= 0;
        }

        if (sight.StartsTheList && cells is [not null, ..])
        {
            after.AddRange(before.Where(item => item.SeenAt >= sight.OpenedAt));
            before.Clear();
        }
        if (sight.EndsTheList && cells is [.., not null]) after.RemoveAll(item => item.SeenAt < sight.OpenedAt);
        items.Clear();
        items.AddRange([.. before, .. seen, .. after]);
    }

    private List<(int Cell, int Item)> Align(IReadOnlyList<SeenCell?> cells)
    {
        var scores = new int[cells.Count + 1, items.Count + 1];
        var steps = new byte[cells.Count + 1, items.Count + 1];
        var best = (Score: 0, Cell: 0, Item: 0);
        for (var cell = 1; cell <= cells.Count; cell++)
        {
            for (var item = 1; item <= items.Count; item++)
            {
                var (score, step) = (0, (byte)0);
                if (cells[cell - 1] is { Picture.IsEmpty: false } seen && seen.Picture.ShowsSameIconAs(items[item - 1].Picture)) (score, step) = (scores[cell - 1, item - 1] + SameIcon, 1);
                if (scores[cell - 1, item] - Skip is var skippedCell && skippedCell > score) (score, step) = (skippedCell, 2);
                if (scores[cell, item - 1] - Skip is var skippedItem && skippedItem > score) (score, step) = (skippedItem, 3);
                (scores[cell, item], steps[cell, item]) = (score, step);
                if (score > best.Score) best = (score, cell, item);
            }
        }
        var pairs = new List<(int, int)>();
        for (var (cell, item) = (best.Cell, best.Item); cell > 0 && item > 0 && steps[cell, item] != 0;)
        {
            var step = steps[cell, item];
            if (step == 1) pairs.Add((cell - 1, item - 1));
            if (step != 3) cell--;
            if (step != 2) item--;
        }
        pairs.Reverse();
        return pairs;
    }

    private static SeenItem ToItem(SeenCell cell, DateTimeOffset now) => new(cell.Picture, cell.Quantity, now);
}
