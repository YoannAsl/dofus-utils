using AtelierDofus.Core.Items;

namespace AtelierDofus.Core.Prices;

public sealed record CraftCost(IReadOnlyList<long?> Subtotals, long Total, int Missing)
{
    public bool IsComplete => Missing == 0;

    public static CraftCost Of(IReadOnlyList<RecipeIngredient> recipe, Func<int, long?> readPrice)
    {
        var subtotals = recipe.Select(ingredient => readPrice(ingredient.Item.Id) * ingredient.Quantity).ToList();
        return new(subtotals, subtotals.Sum() ?? 0, subtotals.Count(subtotal => subtotal is null));
    }
}
