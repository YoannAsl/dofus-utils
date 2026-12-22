using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtelierDofus.App.ViewModels;

public sealed class IngredientViewModel(PriceBook book, RecipeIngredient ingredient) : ObservableObject
{
    public GameItem Item => ingredient.Item;
    public string QuantityText => French.Number(ingredient.Quantity);

    public long? Price
    {
        get => book.Get(ingredient.Item);
        set => book.Set(ingredient.Item, value);
    }

    public string SubtotalText => Price is { } price ? $"{French.Price(price * ingredient.Quantity)} k" : "Prix manquant";

    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed partial class ItemDetailViewModel(PriceBook book, GameItem item, string typeName) : ObservableObject
{
    private IReadOnlyList<RecipeIngredient> recipe = [];

    public GameItem Item { get; } = item;
    public string Description => string.Join(" · ", new[] { typeName, Item.Level is { } level ? $"Niv. {level}" : "", $"n°{Item.Id}" }.Where(part => part.Length > 0));

    public long? Price
    {
        get => book.Get(Item);
        set => book.Set(Item, value);
    }

    [ObservableProperty]
    public partial IReadOnlyList<IngredientViewModel> Ingredients { get; private set; } = [];

    [ObservableProperty]
    public partial string RecipeStatus { get; private set; } = "Aucune recette.";

    public async Task LoadRecipeAsync(DofusDbClient catalog)
    {
        if (!Item.HasRecipe) return;
        RecipeStatus = "Chargement de la recette…";
        try
        {
            var recipes = await catalog.GetRecipesAsync([Item.Id]);
            if (!recipes.TryGetValue(Item.Id, out var found)) throw new System.Net.Http.HttpRequestException();
            recipe = found;
            Ingredients = [.. found.Select(ingredient => new IngredientViewModel(book, ingredient))];
            Refresh();
        }
        catch (System.Net.Http.HttpRequestException)
        {
            RecipeStatus = "Recette indisponible. Rouvre l’objet pour réessayer.";
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Price));
        foreach (var ingredient in Ingredients) ingredient.Refresh();
        if (recipe.Count == 0) return;
        var cost = CraftCost.Of(recipe, id => book.Get(id));
        RecipeStatus = cost.IsComplete
            ? $"Coût de craft · {French.Price(cost.Total)} k"
            : $"Coût incomplet · {cost.Missing} prix {French.Plural(cost.Missing, "manquant")} · Sous-total connu {French.Price(cost.Total)} k";
    }
}
