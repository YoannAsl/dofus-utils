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

    public long? KnownCostOf(IReadOnlyList<RecipeIngredient> recipe) => CostOf(recipe) is { IsComplete: true, Total: > 0 and var total } ? total : null;

    public async Task<long?> KnownCostAsync(GameItem item) => item.HasRecipe && await RecipeOfAsync(item) is { } recipe ? KnownCostOf(recipe) : null;
}
