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

public static class SmithmagicColumns
{
    public const string Item = "Item";
    public const string Level = "Niveau";
    public const string Jet = "Jet";
    public const string Runes = "Runes";
    public const string Price = "Prix item";
    public const string Cost = "Coût / 1 000 dens.";

    public static IReadOnlyList<string> All { get; } = [Item, Level, Jet, Runes, Price, Cost];

    public static bool StartsWithTheHighest(string column) => column is Jet or Runes;

    public static IReadOnlyList<SmithmagicOffer> Sort(IEnumerable<SmithmagicOffer> offers, string column, bool isDescending) => (column, isDescending) switch
    {
        (Item, false) => [.. offers.OrderBy(offer => offer.Candidate.Item.Name, French.Alphabetical)],
        (Item, true) => [.. offers.OrderByDescending(offer => offer.Candidate.Item.Name, French.Alphabetical)],
        _ => TableOrder.Sort(offers, offer => ValueOf(offer, column), isDescending),
    };

    private static IComparable? ValueOf(SmithmagicOffer offer, string column) => column switch
    {
        Level => offer.Candidate.Level,
        Jet => offer.Candidate.MaxValue,
        Price => offer.ItemPrice,
        Cost => offer.CostPerDensity,
        _ => offer.Candidate.RuneUses,
    };
}

public sealed class SmithmagicOfferViewModel(SmithmagicOffer offer, Rune rune, PriceBook book) : ObservableObject
{
    private SmithmagicOffer offer = offer;

    public GameItem Item => offer.Candidate.Item;
    public string TypeText => offer.Candidate.TypeName;
    public string LevelText => French.Number(offer.Candidate.Level);
    public string JetText => offer.Candidate.MinValue == offer.Candidate.MaxValue ? $"{offer.Candidate.MaxValue}" : $"{offer.Candidate.MinValue} à {offer.Candidate.MaxValue}";
    public string? EffectText => rune.Effect?.Label;
    public string UsesText => French.Number(offer.Candidate.RuneUses);
    public string DensityText => $"{Density} dens.";
    public string CostText => offer.CostPerDensity is { } cost ? French.Money(cost) : "–";
    public string CostNote => offer switch
    {
        { ItemPrice: null } => "Prix manquant",
        { RuneCost: null } => "Hors coût runes",
        _ => $"{French.Money(offer.TotalCost!.Value)} total",
    };
    public string Explanation => offer switch
    {
        { ItemPrice: null } => $"Potentiel théorique : {UsesText} {rune.Name} avant de vider {offer.Candidate.MaxValue} {rune.Effect?.Unit}.",
        { RuneCost: null } => "Renseigne le coût de la rune pour comparer le total.",
        _ => $"{French.Money(offer.ItemPrice!.Value)} item + {French.Money(offer.RuneCost!.Value)} runes pour {Density} densité théorique.",
    };

    public long? Price
    {
        get => offer.ItemPrice;
        set => book.Set(Item, value);
    }

    private string Density => French.Decimal(Rounding.Cents(offer.Candidate.PotentialDensity));

    public void Show(SmithmagicOffer latest)
    {
        if (latest == offer) return;
        offer = latest;
        OnPropertyChanged(string.Empty);
    }
}

public sealed partial class SmithmagicSearchViewModel : ObservableObject, ISortableRows
{
    private const int MostShown = 40;

    private readonly EquipmentCatalogue equipment;
    private readonly PriceBook book;
    private IReadOnlyList<SmithmagicCandidate> candidates = [];
    private int matching;
    private bool hasSearched;
    private bool hasFailed;

    public SmithmagicSearchViewModel(EquipmentCatalogue equipment, PriceStore prices, PriceBook book)
    {
        this.equipment = equipment;
        this.book = book;
        Rune = DefaultRune;
        Job = Jobs[0];
        TypeChoices = [AllTypes];
        SelectedType = AllTypes;
        Order = SmithmagicColumns.Runes;
        RunePicker = ItemPickerViewModel.ForDenseRunes("Rune");
        RunePicker.Fill(Rune.ToItem());
        RunePicker.Picked += item => Rune = GameData.DenseRunes.First(rune => rune.Id == item.Id);
        RunePicker.Left += () => RunePicker.Fill(Rune.ToItem());
        prices.Changed += Refresh;
        Refresh();
    }

    public static Rune DefaultRune { get; } = GameData.FindRune("Rune Pa So")!;
    private static Choice<int?> AllTypes { get; } = new("Tous les types", null);

    public ItemPickerViewModel RunePicker { get; }
    public IReadOnlyList<SmithmagicJob> Jobs => SmithmagicJob.All;
    public IReadOnlyList<string> Orders => SmithmagicColumns.All;
    public string SortedBy => Order;
    public bool IsDescending { get; private set; }

    [ObservableProperty]
    public partial ObservableCollection<SmithmagicOfferViewModel> Shown { get; private set; } = [];

    [ObservableProperty]
    public partial Rune Rune { get; private set; }

    [ObservableProperty]
    public partial SmithmagicJob Job { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTypes))]
    public partial IReadOnlyList<Choice<int?>> TypeChoices { get; private set; }

    [ObservableProperty]
    public partial Choice<int?>? SelectedType { get; set; }

    [ObservableProperty]
    public partial string MinLevelText { get; set; } = "";

    [ObservableProperty]
    public partial string MaxLevelText { get; set; } = "";

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial string Order { get; set; }

    [ObservableProperty]
    public partial string? Status { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    public partial bool IsLoading { get; private set; }

    public bool HasTypes => TypeChoices.Count > 1;
    public string RuneNote => $"{Rune.Effect!.Label} · {French.Decimal(Rune.Density)} densité par rune";
    public GameItem? UnpricedRune => Acquisition is null ? Rune.ToItem() : null;
    public string RuneCostText => Acquisition is { } best ? French.Money(best.Cost) : "Prix manquant";
    public string RuneCostNote => Acquisition?.Label ?? "Sans lui, les coûts ne comptent pas les runes.";
    public string CandidatesText => IsLoading ? "…" : IsShown ? $"{French.Number(matching)} / {French.Number(candidates.Count)}" : "0";
    public string? CandidatesNote => !IsLoading && matching > MostShown ? $"Les {MostShown} premiers sont affichés." : null;
    public SmithmagicOfferViewModel? FirstUnpriced => Shown.FirstOrDefault(offer => offer.Price is null);
    public string? MissingText => Shown.Count(offer => offer.Price is null) is > 0 and var missing ? $"Il manque le prix de {French.Number(missing)} {French.Plural(missing, "item")} pour comparer les coûts." : null;
    public string? EmptyMessage => IsLoading ? "Chargement des items compatibles…"
        : hasFailed ? "DofusDB ne répond pas : réessaie dans un instant."
        : !IsShown ? "Lance une recherche pour afficher les items compatibles."
        : candidates.Count == 0 ? $"Aucun item compatible avec {Rune.Name} dans ce métier : change de rune ou de métier."
        : matching == 0 ? "Aucun item ne correspond aux filtres : élargis les niveaux, le type ou le nom."
        : null;

    public string? EmptyAction => !IsLoading && hasFailed ? "Réessayer" : null;

    private RuneAcquisition? Acquisition => RuneAcquisition.Cheapest(Rune, book.Get);
    private bool IsShown => hasSearched && equipment.Has(Job.TypeIds);
    private bool CanSearch => !IsLoading;

    partial void OnRuneChanged(Rune value) => FindCandidates();

    partial void OnJobChanged(SmithmagicJob value) => FindCandidates();

    partial void OnSelectedTypeChanged(Choice<int?>? value) => Refresh();

    partial void OnMinLevelTextChanged(string value) => Refresh();

    partial void OnMaxLevelTextChanged(string value) => Refresh();

    partial void OnSearchTextChanged(string value) => Refresh();

    partial void OnOrderChanged(string value) => Sort(SmithmagicColumns.StartsWithTheHighest(value));

    public void SortBy(string column)
    {
        if (column == Order) Sort(!IsDescending);
        else Order = column;
    }

    private void Sort(bool isDescending)
    {
        IsDescending = isDescending;
        Shown = [];
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchAsync()
    {
        var typeIds = Job.TypeIds;
        hasSearched = true;
        IsLoading = true;
        hasFailed = false;
        Refresh();
        try
        {
            await equipment.ReadAsync(typeIds, index => Status = $"Chargement DofusDB {index + 1} / {typeIds.Count}");
        }
        catch (HttpRequestException)
        {
            hasFailed = true;
        }
        IsLoading = false;
        FindCandidates();
    }

    private void FindCandidates()
    {
        if (RunePicker is null || IsLoading) return;
        candidates = IsShown ? [.. equipment.Of(Job.TypeIds).Select(item => SmithmagicCandidate.Of(item, Rune)).OfType<SmithmagicCandidate>()] : [];
        TypeChoices = [AllTypes, .. candidates.DistinctBy(candidate => candidate.Item.TypeId).OrderBy(candidate => candidate.TypeName, French.Alphabetical).Select(candidate => new Choice<int?>(candidate.TypeName, candidate.Item.TypeId))];
        SelectedType = AllTypes;
        hasFailed &= !IsShown;
        Status = hasFailed ? null
            : IsShown ? $"{French.Number(candidates.Count)} {French.Plural(candidates.Count, "item compatible", "items compatibles")} pour {Rune.Name}."
            : hasSearched ? "Relance une recherche avec les nouveaux critères."
            : null;
        Shown.Clear();
        Refresh();
    }

    private void Refresh()
    {
        if (RunePicker is null) return;
        var found = IsLoading ? [] : SmithmagicColumns.Sort(SmithmagicOffer.Search(candidates, new(SelectedType?.Value, FormNumbers.Quantity(MinLevelText), FormNumbers.Quantity(MaxLevelText), SearchText.Trim()), SmithmagicOrder.Potential, Acquisition?.Cost, book.Get), Order, IsDescending);
        matching = found.Count;
        KeyedRows.Match(Shown, [.. found.Take(MostShown)], row => row.Item.Id, offer => offer.Candidate.Item.Id, offer => new(offer, Rune, book), (row, offer) => row.Show(offer));
        foreach (var name in (string[])[nameof(RuneNote), nameof(UnpricedRune), nameof(MissingText), nameof(RuneCostText), nameof(RuneCostNote), nameof(CandidatesText), nameof(CandidatesNote), nameof(EmptyMessage), nameof(EmptyAction)]) OnPropertyChanged(name);
    }
}
