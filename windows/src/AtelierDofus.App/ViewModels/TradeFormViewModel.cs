using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public enum FormField
{
    Item,
    Quantity,
    Amount,
    Fees,
    UnitCost,
    Coefficient,
    Rune,
    WrongRune,
}

public sealed partial class TradeFormViewModel : ObservableObject
{
    private readonly TradeLog log;
    private readonly PriceBook book;
    private readonly CraftCosts costs;
    private readonly Action<GameItem> openPrices;
    private readonly Notifications notifications;
    private readonly TimeProvider clock;
    private IReadOnlyList<RecipeIngredient>? recipe;
    private string? recipeStatus;
    private CancellationTokenSource? loadingRecipe;

    public TradeFormViewModel(TradeLog log, PriceBook book, CraftCosts costs, ItemSuggestions items, Action<GameItem> openPrices, Notifications notifications, TimeProvider? clock = null)
    {
        this.log = log;
        this.book = book;
        this.costs = costs;
        this.openPrices = openPrices;
        this.notifications = notifications;
        this.clock = clock ?? TimeProvider.System;
        Picker = new(items.CraftableAsync, "Objet", "Aucun objet craftable trouvé.");
        Picker.Edited += OnItemChanged;
        Picker.Picked += _ =>
        {
            OnItemChanged();
            FocusRequested?.Invoke(FormField.Quantity);
        };
    }

    public event Action<FormField>? FocusRequested;

    public ItemPickerViewModel Picker { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSale), nameof(AmountLabel), nameof(SubmitLabel))]
    public partial TradeKind Kind { get; private set; }

    [ObservableProperty]
    public partial string Quantity { get; set; } = "1";

    [ObservableProperty]
    public partial string Amount { get; set; } = "";

    [ObservableProperty]
    public partial string Fees { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(SubmitLabel), nameof(ResetLabel))]
    public partial Trade? Editing { get; private set; }

    [ObservableProperty]
    public partial string? ItemError { get; private set; }

    [ObservableProperty]
    public partial string? QuantityError { get; private set; }

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    public partial string? FeesError { get; private set; }

    public bool IsSale => Kind == TradeKind.Sale;
    public bool IsEditing => Editing is not null;
    public string AmountLabel => IsSale ? "Prix de vente total (k)" : "Coût total (k)";
    public string SubmitLabel => IsEditing ? "Mettre à jour" : IsSale ? "Enregistrer la vente" : "Enregistrer le craft";
    public string ResetLabel => IsEditing ? "Annuler la modification" : "Vider";

    public string? UnitAmountText => AmountValue is > 0 and var amount && QuantityValue is > 1 and var quantity ? $"{French.Money((double)amount / quantity)} / u" : null;
    public string? TaxText => IsSale && AmountValue is > 0 and var amount ? $"2 % = {French.Money(ItemLedger.TaxOn(amount))}" : null;

    public string? Hint => Suggestion is var (label, unit) ? $"{label} · {French.Money(unit)} / u" : IsSale ? null : recipeStatus;
    public string? UseSuggestionText => Suggestion is var (_, unit) && QuantityValue is { } quantity ? $"Utiliser {French.Money(unit * quantity)}" : null;
    public bool CanCompleteRecipe => !IsSale && MissingInRecipe > 0;

    private long? QuantityValue => FormNumbers.Quantity(Quantity);
    private long? AmountValue => FormNumbers.Amount(Amount);
    private int MissingInRecipe => recipe is null ? 0 : costs.CostOf(recipe).Missing;

    private (string Label, long Unit)? Suggestion
    {
        get
        {
            if (Picker.Item is not { } item) return null;
            if (IsSale) return book.Get(item) is { } price ? ("Prix HDV enregistré", price) : null;
            return recipe is not null && costs.CostOf(recipe) is { IsComplete: true } cost ? ("Coût de la recette", cost.Total) : null;
        }
    }

    public void Use(TradeKind kind)
    {
        Kind = kind;
        Amount = Fees = "";
        ForgetErrors();
        LoadRecipe();
    }

    public void Start(TradeKind kind, GameItem item, long quantity, long? amount = null)
    {
        Clear();
        Kind = kind;
        Quantity = $"{quantity}";
        Amount = amount is { } known ? French.Number(known) : "";
        Picker.Fill(item);
        LoadRecipe();
        FocusRequested?.Invoke(FormField.Amount);
    }

    public void AskForItem() => FocusRequested?.Invoke(FormField.Item);

    public void Edit(Trade trade)
    {
        Start(trade.Kind, Items.Of(trade), trade.Quantity);
        Amount = French.Number(trade.Amount);
        Fees = trade.Fees == 0 ? "" : French.Number(trade.Fees);
        Editing = trade;
    }

    public void Forget(string tradeId)
    {
        if (Editing?.Id == tradeId) Clear();
    }

    public void Refresh() => RefreshHints();

    [RelayCommand]
    private void Submit()
    {
        long? fees = !IsSale || string.IsNullOrWhiteSpace(Fees) ? 0 : FormNumbers.Amount(Fees);
        ItemError = Picker.Item is null ? "Choisis l’objet dans la liste." : null;
        QuantityError = QuantityValue is null ? "Écris un entier positif." : null;
        AmountError = AmountValue is not null ? null : IsSale ? "Renseigne le prix de vente total." : "Renseigne le coût total du craft.";
        FeesError = fees is null ? "Écris un nombre positif." : null;
        FormField? wrong = ItemError is not null ? FormField.Item : QuantityError is not null ? FormField.Quantity : AmountError is not null ? FormField.Amount : FeesError is not null ? FormField.Fees : null;
        if (wrong is { } field)
        {
            FocusRequested?.Invoke(field);
            return;
        }
        var item = Picker.Item!;
        var previous = Editing;
        var saved = new Trade(Editing?.Id ?? Guid.NewGuid().ToString(), Editing?.Date ?? SiteDate.Now(clock), Kind, item.Id, item.Name, item.IconId, item.Level, QuantityValue!.Value, AmountValue!.Value, fees!.Value, []);
        log.Save(saved);
        Clear();
        FocusRequested?.Invoke(FormField.Item);
        notifications.Show($"{(saved.Kind == TradeKind.Sale ? "Vente" : "Craft")} {Outcome(saved.Kind, previous is not null)} · {saved.ItemName} · {French.Money(saved.Amount)}", () => PutBack(saved, previous));
    }

    private void PutBack(Trade saved, Trade? previous)
    {
        Forget(saved.Id);
        if (previous is not null) log.Save(previous);
        else log.DeleteTrade(saved.Id);
    }

    private static string Outcome(TradeKind kind, bool isEdit) => (isEdit ? "modifié" : "enregistré") + (kind == TradeKind.Sale ? "e" : "");

    [RelayCommand]
    private void Clear()
    {
        Editing = null;
        Picker.Fill(null);
        Quantity = "1";
        Amount = Fees = "";
        ForgetErrors();
        LoadRecipe();
    }

    [RelayCommand]
    private void UseSuggestion()
    {
        if (Suggestion is var (_, unit) && QuantityValue is { } quantity) Amount = French.Number(unit * quantity);
    }

    [RelayCommand]
    private void UseTax()
    {
        if (AmountValue is { } amount) Fees = French.Number(ItemLedger.TaxOn(amount));
    }

    [RelayCommand]
    private void CompleteRecipe()
    {
        if (Picker.Item is { } item) openPrices(item);
    }

    partial void OnQuantityChanged(string value)
    {
        QuantityError = null;
        RefreshHints();
    }

    partial void OnAmountChanged(string value)
    {
        AmountError = null;
        RefreshHints();
    }

    partial void OnFeesChanged(string value) => FeesError = null;

    private void ForgetErrors() => ItemError = QuantityError = AmountError = FeesError = null;

    private void OnItemChanged()
    {
        ItemError = null;
        LoadRecipe();
    }

    private void LoadRecipe()
    {
        loadingRecipe?.Cancel();
        recipe = null;
        recipeStatus = null;
        if (Kind == TradeKind.Craft && Picker.Item is { HasRecipe: true } item)
        {
            recipeStatus = "Chargement de la recette…";
            loadingRecipe = new();
            _ = LoadRecipeAsync(item, loadingRecipe.Token);
        }
        RefreshHints();
    }

    private async Task LoadRecipeAsync(GameItem item, CancellationToken cancellation)
    {
        var found = await costs.RecipeOfAsync(item);
        if (cancellation.IsCancellationRequested) return;
        recipe = found;
        recipeStatus = found is null ? "Recette indisponible." : null;
        RefreshHints();
    }

    private void RefreshHints()
    {
        if (recipe is not null) recipeStatus = MissingInRecipe is > 0 and var missing ? $"Recette incomplète · {French.MissingPrices(missing)}" : null;
        foreach (var name in new[] { nameof(UnitAmountText), nameof(TaxText), nameof(Hint), nameof(UseSuggestionText), nameof(CanCompleteRecipe) }) OnPropertyChanged(name);
    }
}

public static class Items
{
    public static GameItem Of(Trade trade) => Of(trade.ItemId, trade.ItemName, trade.IconId, trade.Level);

    public static GameItem Of(Shatter shatter) => Of(shatter.ItemId ?? 0, shatter.ItemName, shatter.IconId, shatter.Level);

    public static GameItem Of(ItemLedger ledger) => Of(ledger.ItemId ?? 0, ledger.ItemName, ledger.IconId, ledger.Level);

    public static GameItem Of(SessionItem item) => Of(item.Id, item.Name, item.IconId, item.Level);

    private static GameItem Of(long id, string name, long? iconId, long? level) =>
        new((int)id, name, (int?)level, HasRecipe: true, IconUrl: iconId is { } icon and > 0 ? DofusDbClient.IconUrl((int)icon) : null);
}
