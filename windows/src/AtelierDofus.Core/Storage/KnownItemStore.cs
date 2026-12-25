using AtelierDofus.Core.Items;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.Core.Storage;

public sealed class KnownItemStore
{
    private readonly AtelierDatabase database;
    private readonly Dictionary<long, GameItem> items;

    public KnownItemStore(AtelierDatabase database)
    {
        this.database = database;
        items = database.Query("SELECT id, name, level, type_id, type_name, has_recipe, icon_url FROM known_items", Read).ToDictionary(item => (long)item.Id);
        foreach (var item in GameData.Runes.Select(rune => rune.ToItem()).Concat(GameData.BreedingFuels.Select(fuel => fuel.ToItem()))) items.TryAdd(item.Id, item);
    }

    public GameItem? Find(long id) => items.GetValueOrDefault(id);

    public void Remember(IEnumerable<GameItem> seen)
    {
        var news = seen.Select(WithKnownTypeName).Where(AddsSomething).ToList();
        if (news.Count == 0) return;
        database.InTransaction(() =>
        {
            foreach (var item in news)
            {
                database.Execute(
                    "INSERT OR REPLACE INTO known_items (id, name, level, type_id, type_name, has_recipe, icon_url) VALUES ($id, $name, $level, $typeId, $typeName, $hasRecipe, $iconUrl)",
                    ("$id", item.Id), ("$name", item.Name), ("$level", item.Level), ("$typeId", item.TypeId), ("$typeName", item.TypeName), ("$hasRecipe", item.HasRecipe ? 1 : 0), ("$iconUrl", item.IconUrl));
            }
        });
        foreach (var item in news) items[item.Id] = item;
    }

    private GameItem WithKnownTypeName(GameItem item) =>
        item.TypeName is null && items.TryGetValue(item.Id, out var known) && (item.TypeId ?? known.TypeId) == (known.TypeId ?? item.TypeId) ? item with { TypeName = known.TypeName } : item;

    private bool AddsSomething(GameItem item) =>
        !items.TryGetValue(item.Id, out var known) || (known != item && (item.TypeId is not null || known.TypeId is null));

    private static GameItem Read(SqliteDataReader row) => new(
        row.GetInt32(0),
        row.GetString(1),
        row.IsDBNull(2) ? null : row.GetInt32(2),
        row.IsDBNull(3) ? null : row.GetInt32(3),
        row.IsDBNull(4) ? null : row.GetString(4),
        row.GetInt32(5) != 0,
        row.IsDBNull(6) ? null : row.GetString(6));
}
