using System.Text.RegularExpressions;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Storage;

public sealed partial record CraftEntry(string Key, double Position, long ItemId, string Name, string? IconUrl, long? IconId, long? Level, long Quantity, string Group)
{
    public const string NoGroup = "";
    private const int LongestGroup = 40;

    public string? Icon => IconUrl is { Length: > 0 } url && !url.Contains("undefined", StringComparison.Ordinal) ? url : IconId is > 0 and <= int.MaxValue ? DofusDbClient.IconUrl((int)IconId) : null;

    public static string GroupName(string? typed)
    {
        var name = Spaces().Replace((typed ?? "").Trim(), " ");
        return name.Length <= LongestGroup ? name : name[..LongestGroup];
    }

    public static IReadOnlyList<string> GroupsOf(IEnumerable<CraftEntry> entries) =>
        [.. entries.Select(entry => entry.Group).Where(group => group != NoGroup).Distinct().Order(French.Alphabetical)];

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}

public sealed class CraftListStore(AtelierDatabase database) : SharedTables<IReadOnlyList<CraftEntry>>(database)
{
    private const double GapAfterLast = 2;

    public IReadOnlyList<CraftEntry> Entries => Content;

    public void Add(GameItem item, string group = CraftEntry.NoGroup)
    {
        var name = CraftEntry.GroupName(group);
        if (Entries.FirstOrDefault(entry => entry.ItemId == item.Id && entry.Group == name) is { } known) Write(() => Upsert(known with { Quantity = known.Quantity + 1 }));
        else Write(() => Upsert(new(NewKey(), (Entries.Count > 0 ? Entries[^1].Position : 0) + 1, item.Id, item.Name, item.IconUrl, item.IconId, item.Level, 1, name)));
    }

    public void SetQuantity(string key, long quantity) => Update(key, entry => entry with { Quantity = quantity });

    public void SetGroup(string key, string group) => Update(key, entry => entry with { Group = CraftEntry.GroupName(group) });

    public void SplitOne(string key)
    {
        var index = Entries.Index().Where(entry => entry.Item.Key == key).Select(entry => entry.Index).FirstOrDefault(-1);
        if (index < 0 || Entries[index].Quantity < 2) return;
        var entry = Entries[index];
        var next = index + 1 < Entries.Count ? Entries[index + 1].Position : entry.Position + GapAfterLast;
        Write(() =>
        {
            Upsert(entry with { Quantity = entry.Quantity - 1 });
            Upsert(entry with { Key = NewKey(), Quantity = 1, Position = (entry.Position + next) / 2 });
        });
    }

    public void Remove(IEnumerable<string> keys) => Write(() =>
    {
        foreach (var key in keys) Database.Execute("DELETE FROM craft_list WHERE key = $key", ("$key", key));
    });

    public void PutBack(IEnumerable<CraftEntry> entries) => Write(() =>
    {
        foreach (var entry in entries) Upsert(entry);
    });

    protected override IReadOnlyList<CraftEntry> Read() =>
        Database.Query("SELECT key, position, item_id, item_name, icon_url, icon_id, level, quantity, group_name FROM craft_list ORDER BY position, key", row => new CraftEntry(
            row.GetString(0), row.GetDouble(1), row.GetInt64(2), row.GetString(3) is { Length: > 0 } name ? name : GameItem.FallbackName(row.GetInt64(2)), row.IsDBNull(4) ? null : row.GetString(4),
            TradeLog.OptionalId(row, 5), TradeLog.OptionalId(row, 6), row.GetInt64(7), row.GetString(8)));

    private static string NewKey() => Guid.NewGuid().ToString();

    private void Update(string key, Func<CraftEntry, CraftEntry> change)
    {
        if (Entries.FirstOrDefault(entry => entry.Key == key) is { } entry) Write(() => Upsert(change(entry)));
    }

    private void Upsert(CraftEntry entry) => Database.Execute(
        "INSERT OR REPLACE INTO craft_list (key, position, item_id, item_name, icon_url, icon_id, level, quantity, group_name) VALUES ($key, $position, $itemId, $name, $iconUrl, $iconId, $level, $quantity, $group)",
        ("$key", entry.Key), ("$position", entry.Position), ("$itemId", entry.ItemId), ("$name", entry.Name), ("$iconUrl", entry.IconUrl), ("$iconId", entry.IconId), ("$level", entry.Level),
        ("$quantity", entry.Quantity), ("$group", entry.Group));
}
