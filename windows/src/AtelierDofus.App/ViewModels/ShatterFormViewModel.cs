using System.Collections.ObjectModel;
using System.Globalization;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class ObtainedRuneViewModel : ObservableObject
{
    private readonly Action edited;

    public ObtainedRuneViewModel(Action edited, Rune? rune = null, long? quantity = null)
    {
        this.edited = edited;
        Picker = ItemPickerViewModel.ForRunes(GameData.Runes, GameData.FindRune, "Rune");
        Picker.Fill(rune?.ToItem());
        Quantity = quantity is { } count ? $"{count}" : "";
        Picker.Edited += edited;
        Picker.Picked += _ => edited();
    }

    public ItemPickerViewModel Picker { get; }

    [ObservableProperty]
    public partial string Quantity { get; set; }

    public bool IsEmpty => Picker.Text.Trim().Length == 0 && Quantity.Trim().Length == 0;

    partial void OnQuantityChanged(string value) => edited();
}

public sealed partial class ShatterFormViewModel : ObservableObject
{
    private readonly TradeLog log;
    private readonly PriceBook book;
    private readonly CraftCosts costs;
    private readonly Notifications notifications;
    private readonly TimeProvider clock;
    private bool isFillingCost;
    private bool isCostTyped;

    public ShatterFormViewModel(TradeLog log, PriceBook book, CraftCosts costs, ItemSuggestions items, Notifications notifications, TimeProvider? clock = null)
    {
        this.log = log;
        this.book = book;
        this.costs = costs;
        this.notifications = notifications;
        this.clock = clock ?? TimeProvider.System;
        Picker = new(items.EquipmentAsync, "Objet brisé", "Aucun équipement trouvé.");
        Picker.Edited += OnEdited;
        Picker.Picked += item => _ = OnItemPickedAsync(item);
        Runes.Add(NewRune());
    }

    public event Action<FormField>? FocusRequested;

    public ItemPickerViewModel Picker { get; }
    public ObservableCollection<ObtainedRuneViewModel> Runes { get; } = [];

    [ObservableProperty]
    public partial string Quantity { get; set; } = "1";

    [ObservableProperty]
    public partial string UnitCost { get; set; } = "";

    [ObservableProperty]
    public partial string Coefficient { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(SubmitLabel), nameof(ResetLabel))]
    public partial Shatter? Editing { get; private set; }

    [ObservableProperty]
    public partial string? Errors { get; private set; }

    public bool IsEditing => Editing is not null;
    public string SubmitLabel => IsEditing ? "Mettre à jour le brisage" : "Enregistrer le brisage";
    public string ResetLabel => IsEditing ? "Annuler la modification" : "Vider";

    public string? ItemNotes => Picker.Item is not { } item ? null : string.Join(" · ", new[]
    {
        Stock is var (stock, unitCost) ? $"{French.Number((long)stock)} en stock à {French.Money(unitCost)}/u (craft + FM)" : null,
        book.Get(item) is { } price ? $"prix HDV enregistré {French.Money(price)}" : null,
    }.Where(note => note is not null));

    public string? CostNote => Stock is null ? null : "Compte seulement au-delà du stock.";

    public string ResultText
    {
        get
        {
            var runes = ReadRunes([]);
            if (runes.Count == 0) return "Ajoute les runes obtenues pour voir le résultat.";
            var outcome = ShatterOutcome.Of(FormNumbers.Amount(UnitCost) ?? 0, FormNumbers.Quantity(Quantity) ?? 0, runes);
            var isPartial = outcome.Missing > 0;
            var missing = isPartial ? $" ({French.MissingPrices(outcome.Missing)})" : "";
            return $"Coût {French.Money(outcome.Cost)} · Runes {French.AtLeast(French.Money(outcome.Value), isPartial)}{missing} · Bénéfice {French.AtLeast(French.Gain(outcome.Profit), isPartial)}";
        }
    }

    private (double Count, double UnitCost)? Stock =>
        Picker.Item is { } item && ItemLedger.Summarize(log.Trades, log.Shatters.Where(shatter => shatter.Id != Editing?.Id)).FirstOrDefault(ledger => ledger.Key == ItemLedger.KeyOf(item.Id, "")) is { StockUnitCost: { } unitCost } ledger
            ? (ledger.Stock, Rounding.Whole(unitCost))
            : null;

    public void Start(GameItem item, long quantity, double? unitCost, double? coefficient = null, IEnumerable<(Rune Rune, long Quantity)>? runes = null)
    {
        Fill(item, quantity, unitCost is { } cost ? French.Number((long)Rounding.Whole(cost)) : "", coefficient, runes ?? []);
        FocusRequested?.Invoke(FormField.Rune);
    }

    public void Edit(Shatter shatter)
    {
        Fill(Items.Of(shatter), shatter.Quantity, French.Number((long)shatter.UnitCost), shatter.Coefficient, shatter.Runes.Select(rune => (GameData.SmithmagicRune(rune.RuneId)!, rune.Quantity)));
        Editing = shatter;
        OnEdited();
        FocusRequested?.Invoke(FormField.Quantity);
    }

    public void Forget(string shatterId)
    {
        if (Editing?.Id == shatterId) Clear();
    }

    public void Refresh() => RefreshNotes();

    [RelayCommand]
    private void Submit()
    {
        var problems = new List<string>();
        var quantity = FormNumbers.Quantity(Quantity);
        var unitCost = FormNumbers.Amount(UnitCost);
        var coefficient = FormNumbers.Coefficient(Coefficient);
        if (Picker.Item is null) problems.Add("Choisis l’objet brisé.");
        if (quantity is null) problems.Add("La quantité doit être un entier positif.");
        if (unitCost is null) problems.Add("Renseigne le coût unitaire de l’objet.");
        if (coefficient is null && Coefficient.Trim().Length > 0) problems.Add("Le coefficient doit être un nombre positif.");
        var runes = ReadRunes(problems);
        if (runes.Count == 0) problems.Add("Ajoute au moins une rune obtenue.");
        if (problems.Count > 0 || Picker.Item is not { } item)
        {
            Errors = string.Join(Environment.NewLine, problems);
            return;
        }
        long? itemId = Editing is null ? item.Id : item.Id == (Editing.ItemId ?? 0) ? Editing.ItemId : item.Id;
        var previous = Editing;
        var saved = new Shatter(Editing?.Id ?? Guid.NewGuid().ToString(), Editing?.Date ?? SiteDate.Now(clock), itemId, item.Name, item.IconId, item.Level, quantity!.Value, unitCost!.Value, coefficient, runes);
        log.Save(saved);
        Clear();
        FocusRequested?.Invoke(FormField.Item);
        notifications.Show($"Brisage {(previous is null ? "enregistré" : "modifié")} · {saved.ItemName}", () => PutBack(saved, previous));
    }

    private void PutBack(Shatter saved, Shatter? previous)
    {
        Forget(saved.Id);
        if (previous is not null) log.Save(previous);
        else log.DeleteShatter(saved.Id);
    }

    [RelayCommand]
    private void Clear() => Fill(null, 1, "", null, []);

    [RelayCommand]
    private void AddRune()
    {
        Runes.Add(NewRune());
        OnEdited();
        FocusRequested?.Invoke(FormField.Rune);
    }

    [RelayCommand]
    private void AddRuneAfter(ObtainedRuneViewModel rune)
    {
        if (Runes[^1] == rune) AddRune();
    }

    [RelayCommand]
    private void RemoveRune(ObtainedRuneViewModel rune)
    {
        Runes.Remove(rune);
        if (Runes.Count == 0) Runes.Add(NewRune());
        OnEdited();
    }

    partial void OnQuantityChanged(string value) => OnEdited();
    partial void OnUnitCostChanged(string value)
    {
        isCostTyped = !isFillingCost && value.Trim().Length > 0;
        OnEdited();
    }

    partial void OnCoefficientChanged(string value) => OnEdited();

    private void Fill(GameItem? item, long quantity, string unitCost, double? coefficient, IEnumerable<(Rune Rune, long Quantity)> runes)
    {
        Editing = null;
        Picker.Fill(item);
        Quantity = $"{quantity}";
        FillCost(unitCost);
        Coefficient = coefficient?.ToString(CultureInfo.InvariantCulture).Replace('.', ',') ?? "";
        Runes.Clear();
        foreach (var (rune, count) in runes) Runes.Add(new(OnEdited, rune, count));
        if (Runes.Count == 0) Runes.Add(NewRune());
        OnEdited();
    }

    private void FillCost(string unitCost)
    {
        isFillingCost = true;
        UnitCost = unitCost;
        isFillingCost = isCostTyped = false;
    }

    private ObtainedRuneViewModel NewRune() => new(OnEdited);

    private void OnEdited()
    {
        Errors = null;
        RefreshNotes();
    }

    private void RefreshNotes()
    {
        foreach (var name in new[] { nameof(ItemNotes), nameof(CostNote), nameof(ResultText) }) OnPropertyChanged(name);
    }

    private List<ShatterRune> ReadRunes(List<string> problems)
    {
        var totals = new OrderedDictionary<int, long>();
        foreach (var row in Runes.Where(row => !row.IsEmpty))
        {
            if (row.Picker.Item is not { } rune) problems.Add($"Rune inconnue : « {(row.Picker.Text.Trim() is { Length: > 0 } typed ? typed : "vide")} ».");
            else if (FormNumbers.Quantity(row.Quantity) is not { } quantity) problems.Add($"Quantité invalide pour {rune.Name}.");
            else totals[rune.Id] = totals.GetValueOrDefault(rune.Id) + quantity;
        }
        return [.. totals.Select(entry => new ShatterRune(entry.Key, entry.Value, Editing?.Runes.FirstOrDefault(rune => rune.RuneId == entry.Key)?.Price ?? book.Get(entry.Key)))];
    }

    private async Task OnItemPickedAsync(GameItem item)
    {
        var known = Stock?.UnitCost ?? book.Get(item);
        if (!isCostTyped) FillCost(known is { } cost ? French.Number((long)cost) : "");
        FocusRequested?.Invoke(FormField.Quantity);
        if (isCostTyped || known is not null) return;
        if (await costs.KnownCostAsync(item) is { } craftCost && Picker.Item == item && UnitCost.Trim().Length == 0) FillCost(French.Number(craftCost));
    }
}
