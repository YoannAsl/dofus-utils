namespace AtelierDofus.Core.Inventories;

public sealed record CharacterReadings(string Character, DateTimeOffset? Inventory, DateTimeOffset? Bank)
{
    public static CharacterReadings Of(CharacterItems items) => new(items.Character, items.LastSeen(ItemPlace.Inventory), items.LastSeen(ItemPlace.Bank));
}
