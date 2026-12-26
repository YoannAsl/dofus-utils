using System.Net.Http;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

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

public sealed partial class ItemDetailViewModel(PriceBook book, TradeLog log, DofusDbClient catalog, GameItem item, string typeName) : ObservableObject
{
    private const double UsualCoefficient = 100;
    private const string OldestPrice = "Plus ancien prix : {0}.";
    private const string UndatedPrices = "Des prix sont sans date.";

    private IReadOnlyList<RecipeIngredient> recipe = [];
    private GameItem shattered = item;
    private IReadOnlyList<ShatterLine> lines = [];
    private bool isCoefficientEdited;
    private bool isShowingCoefficient;
    private bool isShatterUnknown = true;
    private CraftCost? craft;
    private ShatterForecast? forecast;
    private ItemVerdict verdict = new(null, null, null, false);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Description))]
    public partial GameItem Item { get; private set; } = item;

    public string Description => string.Join(" · ", new[] { typeName, Item.Level is { } level ? $"Niv. {level}" : "", $"n°{Item.Id}" }.Where(part => part.Length > 0));

    public long? Price
    {
        get => book.Get(Item);
        set => book.Set(Item, value);
    }

    [ObservableProperty]
    public partial IReadOnlyList<IngredientViewModel> Ingredients { get; private set; } = [];

    [ObservableProperty]
    public partial string? RecipeStatus { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FailureText))]
    public partial bool HasRecipeFailed { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FailureText))]
    public partial bool HasShatterFailed { get; private set; }

    public string? FailureText => (HasRecipeFailed, HasShatterFailed) switch
    {
        (true, true) => "Recette et brisage indisponibles : DofusDB ne répond pas.",
        (true, false) => "Recette indisponible : DofusDB ne répond pas.",
        (false, true) => "Brisage indisponible : DofusDB ne répond pas.",
        _ => null,
    };

    [ObservableProperty]
    public partial string CoefficientText { get; set; } = "";

    public bool CanShatter => lines.Count > 0;

    public bool IsSaleBest => CanShatter && verdict.Best == ItemUse.Sell;
    public string SaleText => verdict.Sale is { } sale ? French.Money(sale.Value) : "–";
    public string SaleNote => Price is null ? "Renseigne le prix HDV." : "Net de 2 % de taxe.";
    public string? SaleAge => AgeOf([Item.Id], "Prix vu {0}.", "Prix sans date.");

    public bool IsShatterBest => CanShatter && verdict.Best == ItemUse.Shatter;
    public string ShatterText => verdict.Shatter is { } shatter ? Text(shatter, French.Money) : "–";
    public string? RunesText => forecast?.BestKnown is { } best ? French.AtLeast(French.Money(best.Value), forecast.Missing > 0) : null;
    public string ShatterNote => forecast is null ? "Coefficient inconnu. Saisis celui affiché en jeu."
        : forecast.BestKnown is not { } best ? "Renseigne le prix des runes."
        : $"{RunesText} de runes, moins 2 % de taxe. {(best.FocusedLine is { } index ? $"Focus {lines[index].Label}" : "Sans focus")}, jets moyens.";
    public string? MissingRunes => French.MissingPrices([.. UnpricedRunes.Select(rune => rune.ShortName)]);
    public string? ShatterAge => forecast is null ? null : AgeOf(RuneIds, OldestPrice, UndatedPrices);

    public string CraftText => verdict.Craft is { } cost ? Text(cost, French.Money) : "–";
    public string? CraftNote => craft is null ? RecipeStatus : craft.IsComplete ? null : $"{French.MissingPrices(craft.Missing)} dans la recette.";
    public string? CraftAge => AgeOf(IngredientIds, OldestPrice, UndatedPrices);

    public string? OwnedAnswer
    {
        get
        {
            if (!CanShatter) return null;
            if (verdict.Sale is not { } sale) return forecast is null ? "Renseigne le prix HDV et le coefficient pour comparer." : "Renseigne le prix HDV pour comparer.";
            if (forecast is null) return AnswerFromThreshold((long)sale.Value);
            if (verdict.ShatterOverSale is not { } difference) return "Renseigne le prix des runes pour comparer.";
            var answer = verdict.Best switch
            {
                ItemUse.Shatter => $"Brise-le : {Spoken(difference, French.Money)} de plus que la vente.",
                ItemUse.Sell => $"Vends-le : {French.Money(-difference.Value)} de plus que le brisage.",
                _ when difference.Bound != Bound.Exact => "La vente est devant pour l’instant, à confirmer avec les prix de runes manquants.",
                _ => "La vente et le brisage rapportent autant.",
            };
            return answer + OldPriceWarning([Item.Id, .. RuneIds]);
        }
    }

    public string? CraftAnswer
    {
        get
        {
            if (!Item.HasRecipe || craft is null) return null;
            if (verdict.Craft is null) return "Renseigne les prix de la recette.";
            var uses = verdict.Best == ItemUse.Shatter ? new[] { ItemUse.Shatter, ItemUse.Sell } : [ItemUse.Sell, ItemUse.Shatter];
            var gains = uses.Select(use => (Use: use, Gain: verdict.GainOf(use))).Where(option => option.Gain is not null).Select(option => (option.Use, Gain: option.Gain!.Value)).ToList();
            if (gains.Count == 0) return CanShatter ? "Renseigne le prix HDV ou le coefficient pour connaître le gain." : "Renseigne le prix HDV pour connaître le gain.";
            var amounts = string.Join(", ", gains.Select(option => $"{Spoken(option.Gain, French.Gain)} {(option.Use == ItemUse.Sell ? "en le vendant" : "en le brisant")}"));
            var isWhole = !isShatterUnknown && (!CanShatter || gains.Count == uses.Length);
            var lead = verdict.Best is { } best && verdict.GainOf(best) is { IsSurelyPositive: true } ? best == ItemUse.Sell ? "Crafte-le pour le vendre : " : "Crafte-le pour le briser : "
                : gains.Any(option => option.Gain.IsSurelyPositive) ? "Crafte-le, c’est rentable : "
                : isWhole && gains.All(option => option.Gain.IsSurelyNegative) ? "Ne le crafte pas : "
                : gains.Any(option => option.Gain is { IsSurelyNegative: false, Bound: not Bound.Exact }) ? "À confirmer avec les prix manquants : "
                : "";
            var used = gains.SelectMany(option => option.Use == ItemUse.Sell ? [Item.Id] : RuneIds).Concat(IngredientIds);
            return $"{lead}{amounts}.{OldPriceWarning(used)}";
        }
    }

    private IEnumerable<long> RuneIds => lines.Where(line => line.GivesRune).Select(line => (long)line.Rune!.Id);
    private IEnumerable<long> IngredientIds => recipe.Select(ingredient => (long)ingredient.Item.Id);
    private double? Coefficient => FormNumbers.Coefficient(CoefficientText);
    private IEnumerable<Rune> UnpricedRunes => lines.Where(line => line.GivesRune && book.Get(line.Rune!.Id) is null).Select(line => line.Rune!);

    public Task LoadAsync()
    {
        ShowSavedCoefficient();
        Refresh();
        return RetryAsync();
    }

    [RelayCommand]
    private async Task RetryAsync()
    {
        var hadRecipe = Item.HasRecipe;
        await Task.WhenAll(LoadRecipeAsync(), LoadShatterAsync());
        if (Item.HasRecipe != hadRecipe) await LoadRecipeAsync();
    }

    public void Refresh()
    {
        if (!isCoefficientEdited) ShowSavedCoefficient();
        Compute();
        foreach (var ingredient in Ingredients) ingredient.Refresh();
    }

    [RelayCommand]
    private void RememberCoefficient()
    {
        if (!isCoefficientEdited) return;
        isCoefficientEdited = false;
        if (Coefficient is { } coefficient) log.SaveCoefficient(Item.Id, coefficient);
        Refresh();
    }

    partial void OnCoefficientTextChanged(string value)
    {
        if (isShowingCoefficient) return;
        isCoefficientEdited = true;
        Compute();
    }

    private void ShowSavedCoefficient()
    {
        isShowingCoefficient = true;
        CoefficientText = log.CoefficientOf(Item.Id) is { } saved ? FormNumbers.CoefficientText(saved) : "";
        isShowingCoefficient = false;
    }

    private void Compute()
    {
        craft = recipe.Count == 0 ? null : CraftCost.Of(recipe, id => book.Get(id));
        forecast = CanShatter && Coefficient is { } coefficient ? ForecastAt(coefficient) : null;
        verdict = ItemVerdict.Of(Price, forecast, craft, CanShatter);
        foreach (var name in ComputedNames) OnPropertyChanged(name);
    }

    private static readonly string[] ComputedNames =
    [
        nameof(Price), nameof(CanShatter), nameof(IsSaleBest), nameof(SaleText), nameof(SaleNote), nameof(SaleAge), nameof(IsShatterBest), nameof(ShatterText), nameof(RunesText), nameof(ShatterNote), nameof(MissingRunes), nameof(ShatterAge),
        nameof(CraftText), nameof(CraftNote), nameof(CraftAge), nameof(OwnedAnswer), nameof(CraftAnswer),
    ];

    private ShatterForecast ForecastAt(double coefficient) => ShatterForecast.Of(shattered, coefficient, lines, book.Get);

    private string AnswerFromThreshold(long sale)
    {
        if (ForecastAt(UsualCoefficient) is not { BestKnown: { } usual } known || ShatterForecast.BreakEvenCoefficient(sale, UsualCoefficient, ItemVerdict.AfterTax((long)usual.Value)) is not { } threshold) return "Renseigne le coefficient et le prix des runes pour comparer.";
        var percent = $"{French.Number((long)threshold)} %";
        var answer = known.Missing > 0 ? $"Brise-le si le coefficient dépasse environ {percent}, ou même moins : il manque des prix de runes." : $"Brise-le si le coefficient dépasse environ {percent}, sinon vends-le.";
        return answer + OldPriceWarning([Item.Id, .. RuneIds]);
    }

    private string? AgeOf(IEnumerable<long> itemIds, string whenOld, string whenUndated)
    {
        var priced = itemIds.Where(id => book.Get(id) is not null).ToList();
        if (priced.Any(id => book.DateOf(id) is null)) return whenUndated;
        return OldestAge(priced) is { } age ? string.Format(French.Culture, whenOld, age) : null;
    }

    private string? OldestAge(IEnumerable<long> itemIds) =>
        itemIds.Where(id => book.Get(id) is not null).Select(book.DateOf).Min() is { } oldest && !PriceBook.IsRecent(oldest) ? French.Ago(DateTimeOffset.UtcNow - oldest) : null;

    private string OldPriceWarning(IEnumerable<long> itemIds) => OldestAge(itemIds) is { } age ? $" À revérifier : un prix a été vu {age}." : "";

    private static string Spoken(Estimate estimate, Func<double, string> format) => estimate.Bound switch
    {
        Bound.AtLeast => $"au moins {format(estimate.Value)}",
        Bound.AtMost => $"au mieux {format(estimate.Value)}",
        _ => format(estimate.Value),
    };

    private static string Text(Estimate estimate, Func<double, string> format) => estimate.Bound switch
    {
        Bound.AtLeast => $"≥ {format(estimate.Value)}",
        Bound.AtMost => $"≤ {format(estimate.Value)}",
        _ => format(estimate.Value),
    };

    private async Task LoadRecipeAsync()
    {
        HasRecipeFailed = false;
        RecipeStatus = null;
        if (!Item.HasRecipe) return;
        RecipeStatus = "Chargement de la recette…";
        try
        {
            var recipes = await catalog.GetRecipesAsync([Item.Id]);
            if (!recipes.TryGetValue(Item.Id, out var found)) throw new HttpRequestException();
            recipe = found;
            Ingredients = [.. found.Select(ingredient => new IngredientViewModel(book, ingredient))];
            RecipeStatus = null;
        }
        catch (HttpRequestException)
        {
            RecipeStatus = "Recette indisponible.";
            HasRecipeFailed = true;
        }
        Compute();
    }

    private async Task LoadShatterAsync()
    {
        HasShatterFailed = false;
        try
        {
            if (Item.TypeId is not { } known || IsSmithmagic(known))
            {
                var loaded = await catalog.GetWithEffectsAsync(Item.Id);
                Item = loaded.Item;
                var built = ShatterLine.Of(loaded);
                if (loaded.Item.TypeId is { } type && IsSmithmagic(type) && built.Any(line => line.GivesRune)) (shattered, lines) = (loaded.Item, built);
            }
            isShatterUnknown = false;
        }
        catch (HttpRequestException)
        {
            HasShatterFailed = true;
        }
        Compute();
    }

    private static bool IsSmithmagic(int typeId) => DofusDbClient.SmithmagicTypeIds.Contains(typeId);
}
