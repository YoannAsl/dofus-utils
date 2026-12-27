using System.Collections.ObjectModel;
using System.Net.Http;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed class GroupFilterViewModel(string? group, Action<GroupFilterViewModel> toggle) : ObservableObject
{
    private bool isSelected;

    public string? Group { get; } = group;
    public string Label => Group switch { null => "Tous", CraftEntry.NoGroup => "Sans groupe", _ => Group };

    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (value != isSelected) toggle(this);
            OnPropertyChanged();
        }
    }

    public void Show(bool latest)
    {
        isSelected = latest;
        OnPropertyChanged(nameof(IsSelected));
    }
}

public sealed partial class CraftLineViewModel(CraftLineCost cost, bool hasFailed, CraftListStore store, PriceBook book) : ObservableObject
{
    private CraftLineCost cost = cost;
    private long? price = book.Get(cost.Entry.ItemId);
    private bool hasFailed = hasFailed;
    private string quantityText = $"{cost.Entry.Quantity}";

    public string Key => cost.Entry.Key;
    public string Name => cost.Entry.Name;
    public GameItem Item => new((int)cost.Entry.ItemId, Name, (int?)cost.Entry.Level, HasRecipe: true, IconUrl: cost.Entry.Icon);
    public string? LevelText => cost.Entry.Level is { } level ? $"Niv. {level}" : null;
    public bool CanSplit => cost.Entry.Quantity > 1;

    public string QuantityText
    {
        get => quantityText;
        set
        {
            quantityText = value;
            if (FormNumbers.Quantity(value) is { } quantity && quantity != cost.Entry.Quantity) store.SetQuantity(Key, quantity);
        }
    }

    public string Group
    {
        get => cost.Entry.Group;
        set
        {
            if (CraftEntry.GroupName(value) != cost.Entry.Group) store.SetGroup(Key, value);
            OnPropertyChanged();
        }
    }

    public long? Price
    {
        get => price;
        set => book.Set(Item, value);
    }

    public string UnitCostText => hasFailed ? "Recette indisponible" : cost.UnitCost switch
    {
        null => "…",
        0 when cost.Missing > 0 => "",
        { } unit => $"{AtLeast}{French.Money(unit)}",
    };
    public string SubtotalText => cost.Subtotal is not { } subtotal || (subtotal == 0 && cost.Missing > 0) ? "–" : $"{AtLeast}{French.Money(subtotal)}";
    public string? MissingText => cost.Missing > 0 ? French.MissingPrices(cost.Missing) : null;

    public double? Difference => DifferenceFrom(price)?.Value;
    public bool IsDifferenceAtMost => DifferenceFrom(price) is { Bound: Bound.AtMost };
    public string? DifferenceHint => DifferenceFrom(price - ItemLedger.TaxOn(price ?? 0)) is { } afterTax ? $"Net de 2 % de taxe : {EstimateText.Spoken(afterTax, French.Gain)}" : null;

    private Estimate? DifferenceFrom(long? amount) =>
        amount is { } income && cost.UnitCost is > 0 and var unit ? new Estimate(income).Minus(new(unit, cost.Missing > 0 ? Bound.AtLeast : Bound.Exact)) : null;

    private string AtLeast => cost.Missing > 0 ? "≥ " : "";

    public void Show(CraftLineCost latest, bool failed)
    {
        var latestPrice = book.Get(latest.Entry.ItemId);
        if (latest == cost && failed == hasFailed && latestPrice == price) return;
        if (FormNumbers.Quantity(quantityText) != latest.Entry.Quantity) quantityText = $"{latest.Entry.Quantity}";
        (cost, hasFailed, price) = (latest, failed, latestPrice);
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private void RestoreQuantity()
    {
        quantityText = $"{cost.Entry.Quantity}";
        OnPropertyChanged(nameof(QuantityText));
    }

    [RelayCommand]
    private void SplitOne() => store.SplitOne(Key);
}

public sealed class ShoppingLineViewModel(ShoppingLine line, PriceBook book) : ObservableObject
{
    private ShoppingLine line = line;

    public GameItem Item => line.Item;
    public string QuantityText => French.Number(line.Quantity);
    public string SubtotalText => line.Subtotal is { } subtotal ? French.Money(subtotal) : "Prix manquant";

    public long? Price
    {
        get => line.UnitPrice;
        set => book.Set(line.Item, value);
    }

    public void Show(ShoppingLine latest)
    {
        if (latest == line) return;
        line = latest;
        OnPropertyChanged(string.Empty);
    }
}

public enum CraftListTab
{
    Crafts,
    Shopping,
}

public sealed partial class CraftListViewModel : ObservableObject
{
    private readonly CraftListStore store;
    private readonly PriceBook book;
    private readonly DofusDbClient dofusDb;
    private readonly Notifications notifications;
    private readonly Dictionary<long, IReadOnlyList<RecipeIngredient>> recipes = [];
    private readonly HashSet<long> failed = [];
    private readonly HashSet<long> loading = [];
    private readonly HashSet<string> chosenGroups = [];
    private readonly HashSet<int> shownFirst = [];

    public CraftListViewModel(CraftListStore store, PriceStore prices, PriceBook book, DofusDbClient dofusDb, ItemSuggestions items, Notifications notifications)
    {
        this.store = store;
        this.book = book;
        this.dofusDb = dofusDb;
        this.notifications = notifications;
        Picker = new(items.CraftableAsync, "Ajouter un objet", "Aucun objet craftable trouvé.");
        Picker.Picked += item =>
        {
            Picker.Fill(null);
            store.Add(item, SelectedGroups is [var only] ? only : CraftEntry.NoGroup);
        };
        store.Changed += Refresh;
        prices.Changed += Refresh;
        Refresh();
    }

    public ItemPickerViewModel Picker { get; }
    public ObservableCollection<CraftLineViewModel> Lines { get; } = [];
    public ObservableCollection<ShoppingLineViewModel> Shopping { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyMessage), nameof(EmptyAction))]
    public partial CraftListTab Tab { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<GroupFilterViewModel> Filters { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> Groups { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalText), nameof(TotalNote), nameof(MissingText), nameof(ItemsText), nameof(RecipesNote), nameof(ShoppingText), nameof(EmptyMessage), nameof(EmptyAction), nameof(ClearText))]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    public partial CraftListCost Cost { get; private set; } = new([], [], 0);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyMessage), nameof(EmptyAction))]
    public partial bool HasFailed { get; private set; }

    public string TotalText => Cost.Total > 0 || Cost.Lines.Count == 0 ? $"{(Cost.MissingPrices > 0 || Cost.PendingRecipes > 0 ? "≥ " : "")}{French.Money(Cost.Total)}" : "–";
    public string TotalNote => Cost switch
    {
        { PendingRecipes: > 0 } => HasFailed ? "Recettes indisponibles" : "Chargement des recettes…",
        _ => "",
    };
    public string? MissingText => Cost.PendingRecipes > 0 ? null : French.MissingPrices([.. Cost.Shopping.Where(line => line.UnitPrice is null).Select(line => line.Item.Name)]);
    public ShoppingLineViewModel? FirstUnpriced => Shopping.FirstOrDefault(line => line.Price is null);
    public string ItemsText => French.Number(Cost.Lines.Sum(line => line.Entry.Quantity));
    public string RecipesNote => Cost.Lines.DistinctBy(line => line.Entry.ItemId).Count() is > 0 and var count ? $"{count} {French.Plural(count, "recette")}" : "";
    public string ShoppingText => Cost.PendingRecipes == 0 ? French.Number(Cost.Shopping.Count) : Cost.Shopping.Count == 0 ? "–" : French.AtLeast(French.Number(Cost.Shopping.Count), true);
    public string? EmptyMessage => Cost.Lines.Count == 0 ? "Aucun objet dans la liste : cherche un objet craftable pour l’ajouter."
        : Tab == CraftListTab.Crafts || Cost.Shopping.Count > 0 ? null
        : HasFailed ? "DofusDB ne répond pas : réessaie dans un instant."
        : "Chargement des recettes…";
    public string? EmptyAction => EmptyMessage is not null && Cost.Lines.Count > 0 && HasFailed ? "Réessayer" : null;
    public string ClearText => SelectedGroups.Count switch { 0 => "Vider la liste", 1 => "Vider ce groupe", _ => "Vider ces groupes" };

    private bool HasLines => Cost.Lines.Count > 0;
    private List<string> SelectedGroups => Groups.Count == 0 ? [] : [.. Groups.Append(CraftEntry.NoGroup).Where(group => chosenGroups.Contains(group) && store.Entries.Any(entry => entry.Group == group))];

    public static IReadOnlyList<CraftEntry> InGroups(IReadOnlyList<CraftEntry> entries, IReadOnlyCollection<string> groups) =>
        groups.Count == 0 ? entries : [.. entries.Where(entry => groups.Contains(entry.Group))];

    public void ShowMissingPrices()
    {
        shownFirst.Clear();
        shownFirst.UnionWith(Cost.Shopping.Where(line => line.UnitPrice is null).Select(line => line.Item.Id));
        Tab = CraftListTab.Shopping;
        ShowShopping();
    }

    partial void OnTabChanged(CraftListTab value)
    {
        if (value == CraftListTab.Shopping || shownFirst.Count == 0) return;
        shownFirst.Clear();
        ShowShopping();
    }

    [RelayCommand]
    private void Retry()
    {
        failed.Clear();
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(HasLines))]
    private void Clear()
    {
        var removed = Cost.Lines.Select(line => line.Entry).ToList();
        chosenGroups.Clear();
        Remove(removed, $"{removed.Count} {French.Plural(removed.Count, "ligne retirée", "lignes retirées")} de la liste de craft");
    }

    [RelayCommand]
    private void RemoveLine(CraftLineViewModel line) => Remove([.. store.Entries.Where(entry => entry.Key == line.Key)], $"Retiré de la liste de craft · {line.Name}");

    private void Remove(IReadOnlyList<CraftEntry> entries, string message)
    {
        store.Remove(entries.Select(entry => entry.Key));
        notifications.Show(message, () => store.PutBack(entries));
    }

    private void ToggleFilter(GroupFilterViewModel filter)
    {
        if (filter.Group is not { } group) chosenGroups.Clear();
        else if (!chosenGroups.Remove(group)) chosenGroups.Add(group);
        Refresh();
    }

    private void Refresh()
    {
        ShowFilters();
        var entries = InGroups(store.Entries, SelectedGroups);
        Cost = CraftListCost.Of(entries, recipes.GetValueOrDefault, id => book.Get(id));
        HasFailed = entries.Any(entry => failed.Contains(entry.ItemId));
        OnPropertyChanged(nameof(TotalNote));
        KeyedRows.Match(Lines, Cost.Lines, row => row.Key, line => line.Entry.Key, line => new(line, failed.Contains(line.Entry.ItemId), store, book), (row, line) => row.Show(line, failed.Contains(line.Entry.ItemId)));
        ShowShopping();
        _ = LoadRecipesAsync([.. entries.Select(entry => entry.ItemId).Where(id => !recipes.ContainsKey(id) && !failed.Contains(id) && !loading.Contains(id)).Distinct()]);
    }

    private void ShowShopping() =>
        KeyedRows.Match(Shopping, [.. Cost.Shopping.OrderBy(line => !shownFirst.Contains(line.Item.Id))], row => row.Item.Id, line => line.Item.Id, line => new(line, book), (row, line) => row.Show(line));

    private void ShowFilters()
    {
        var groups = CraftEntry.GroupsOf(store.Entries);
        if (!groups.SequenceEqual(Groups)) Groups = groups;
        List<string?> offered = groups.Count == 0 ? [] : [null, .. groups, .. store.Entries.Any(entry => entry.Group == CraftEntry.NoGroup) ? [CraftEntry.NoGroup] : Array.Empty<string>()];
        if (!offered.SequenceEqual(Filters.Select(filter => filter.Group))) Filters = [.. offered.Select(group => new GroupFilterViewModel(group, ToggleFilter))];
        var selected = SelectedGroups;
        foreach (var filter in Filters) filter.Show(filter.Group is { } group ? selected.Contains(group) : selected.Count == 0);
    }

    private async Task LoadRecipesAsync(IReadOnlyList<long> items)
    {
        if (items.Count == 0) return;
        loading.UnionWith(items);
        try
        {
            foreach (var (id, recipe) in await dofusDb.GetRecipesAsync([.. items.Select(id => (int)id)])) recipes[id] = recipe;
        }
        catch (HttpRequestException)
        {
        }
        loading.ExceptWith(items);
        failed.UnionWith(items.Where(id => !recipes.ContainsKey(id)));
        Refresh();
    }
}
