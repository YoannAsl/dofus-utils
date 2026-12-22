using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Core.Prices;

public sealed record CraftLineCost(CraftEntry Entry, long? UnitCost, int Missing)
{
    public long? Subtotal => UnitCost * Entry.Quantity;
}

public sealed record ShoppingLine(GameItem Item, long Quantity, long? UnitPrice)
{
    public long? Subtotal => UnitPrice * Quantity;
}

public sealed record CraftListCost(IReadOnlyList<CraftLineCost> Lines, IReadOnlyList<ShoppingLine> Shopping, int PendingRecipes)
{
    public long Total { get; } = Shopping.Sum(line => line.Subtotal) ?? 0;
    public int MissingPrices { get; } = Shopping.Count(line => line.UnitPrice is null);

    public static CraftListCost Of(IReadOnlyList<CraftEntry> entries, Func<long, IReadOnlyList<RecipeIngredient>?> recipeOf, Func<int, long?> readPrice)
    {
        var needed = new OrderedDictionary<int, (GameItem Item, long Quantity)>();
        var lines = new List<CraftLineCost>();
        foreach (var entry in entries)
        {
            if (recipeOf(entry.ItemId) is not { } recipe)
            {
                lines.Add(new(entry, null, 0));
                continue;
            }
            foreach (var ingredient in recipe)
            {
                var (item, quantity) = needed.GetValueOrDefault(ingredient.Item.Id, (ingredient.Item, 0));
                needed[ingredient.Item.Id] = (item, quantity + ingredient.Quantity * entry.Quantity);
            }
            var cost = CraftCost.Of(recipe, readPrice);
            lines.Add(new(entry, cost.Total, cost.Missing));
        }
        return new(lines, [.. needed.Values.Select(line => new ShoppingLine(line.Item, line.Quantity, readPrice(line.Item.Id)))], lines.Count(line => line.UnitCost is null));
    }
}
