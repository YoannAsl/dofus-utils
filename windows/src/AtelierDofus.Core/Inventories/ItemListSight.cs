namespace AtelierDofus.Core.Inventories;

public enum ItemPlace
{
    Inventory,
    Bank,
}

public sealed record SeenCell(CellPicture Picture, int? Quantity);

public sealed record ItemListSight(ItemPlace Place, int Tab, bool ShowsWholeTab, bool StartsTheList, bool EndsTheList, IReadOnlyList<SeenCell?> Cells, DateTimeOffset OpenedAt);
