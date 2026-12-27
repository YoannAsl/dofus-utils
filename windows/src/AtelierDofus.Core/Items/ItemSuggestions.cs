namespace AtelierDofus.Core.Items;

public sealed class ItemSuggestions(DofusDbClient dofusDb, ItemCatalogue catalogue)
{
    private const int Count = 8;

    public async Task<IReadOnlyList<GameItem>> AnyAsync(string name, CancellationToken cancellation = default) =>
        catalogue.Names is { } names
            ? await Task.Run(() => names.Search(name, Count, _ => true), cancellation)
            : await dofusDb.SearchByNameAsync(name, cancellation);

    public IReadOnlyList<string> OthersWithIcon(GameItem item) => item.IconId is { } icon && catalogue.Names is { } names ? names.NamesWithIcon(icon, item.Id) : [];

    public async Task<IReadOnlyList<GameItem>> CraftableAsync(string name, CancellationToken cancellation = default) =>
        catalogue.Names is { } names
            ? await Task.Run(() => names.Search(name, Count, item => item.HasRecipe), cancellation)
            : await dofusDb.SearchCraftableAsync(name, cancellation);

    public async Task<IReadOnlyList<GameItem>> EquipmentAsync(string name, CancellationToken cancellation = default) =>
        catalogue.Names is { KnowsTypes: true } names
            ? await Task.Run(() => names.Search(name, Count, item => item.TypeId is { } type && DofusDbClient.SmithmagicTypeIds.Contains(type)), cancellation)
            : await dofusDb.SearchEquipmentAsync(name, cancellation);
}
