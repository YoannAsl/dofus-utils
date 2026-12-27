namespace AtelierDofus.Core.Inventories;

public sealed class CharacterItems(string character, IEnumerable<ItemList> lists)
{
    private readonly List<ItemList> lists = [.. lists];

    public string Character { get; } = character;
    public IReadOnlyList<ItemList> Lists => lists;

    public DateTimeOffset? LastSeen(ItemPlace place) => lists.Where(list => list.Place == place).SelectMany(list => list.Items).Select(item => (DateTimeOffset?)item.SeenAt).Max();

    public void Note(ItemListSight sight, DateTimeOffset now)
    {
        var list = lists.Find(known => known.Place == sight.Place && known.Tab == sight.Tab);
        if (list is null) lists.Add(list = new(sight.Place, sight.Tab, []));
        list.Note(sight, now);
    }
}
