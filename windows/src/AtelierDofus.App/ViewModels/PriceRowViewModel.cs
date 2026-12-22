using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtelierDofus.App.ViewModels;

public sealed partial class PriceRowViewModel(PriceBook book, GameItem item, string typeName) : ObservableObject
{
    private static readonly TimeSpan Recent = TimeSpan.FromDays(7);

    private IReadOnlyList<RecipeIngredient>? recipe;
    private bool recipeFailed;

    public GameItem Item { get; } = item;
    public string Name => Item.Name;
    public string TypeName { get; } = typeName;
    public int? Level => Item.Level;

    public long? Price
    {
        get => book.Get(Item);
        set => book.Set(Item, value);
    }

    public DateTimeOffset? SeenAt => book.DateOf(Item);
    public string SeenText => SeenAt is { } date ? French.Ago(DateTimeOffset.UtcNow - date) : "–";
    public string? SeenHint => SeenAt is { } date ? $"Prix du {date.ToLocalTime():d MMMM yyyy à HH:mm}" : null;
    public bool IsRecent => SeenAt is { } date && DateTimeOffset.UtcNow - date < Recent;

    public bool NeedsRecipe => Item.HasRecipe && recipe is null;

    public long? CraftCostValue => Cost is { } cost && cost.Missing < cost.Subtotals.Count ? cost.Total : null;

    public string CraftCostText
    {
        get
        {
            if (!Item.HasRecipe) return "–";
            if (recipeFailed) return "Indisponible";
            if (Cost is not { } cost) return "…";
            if (cost.IsComplete) return French.Price(cost.Total);
            return cost.Missing == cost.Subtotals.Count ? "Prix manquants" : $"≥ {French.Price(cost.Total)}";
        }
    }

    public string? CraftCostHint => Cost is { Missing: > 0 } cost ? $"{cost.Missing} prix {French.Plural(cost.Missing, "manquant")}" : null;

    private CraftCost? Cost => recipe is null ? null : CraftCost.Of(recipe, id => book.Get(id));

    public void ReceiveRecipe(IReadOnlyList<RecipeIngredient>? received)
    {
        recipe = received;
        recipeFailed = received is null;
        Refresh();
    }

    public void RefreshAge()
    {
        foreach (var name in new[] { nameof(SeenText), nameof(IsRecent) }) OnPropertyChanged(name);
    }

    public void Refresh() => OnPropertyChanged(string.Empty);
}
