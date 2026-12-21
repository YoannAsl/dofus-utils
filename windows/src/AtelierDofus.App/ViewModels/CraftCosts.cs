using System.Net.Http;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;

namespace AtelierDofus.App.ViewModels;

public sealed class CraftCosts(DofusDbClient catalog, PriceBook book)
{
    public async Task<IReadOnlyList<RecipeIngredient>?> RecipeOfAsync(GameItem item, CancellationToken cancellation = default)
    {
        try
        {
            return (await catalog.GetRecipesAsync([item.Id], cancellation)).GetValueOrDefault(item.Id);
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    public CraftCost CostOf(IReadOnlyList<RecipeIngredient> recipe) => CraftCost.Of(recipe, id => book.Get(id));

    public async Task<long?> KnownCostAsync(GameItem item)
    {
        if (!item.HasRecipe || await RecipeOfAsync(item) is not { } recipe) return null;
        var cost = CostOf(recipe);
        return cost.IsComplete && cost.Total > 0 ? cost.Total : null;
    }
}
