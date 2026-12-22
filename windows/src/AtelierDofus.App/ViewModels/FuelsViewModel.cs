using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtelierDofus.App.ViewModels;

public sealed class FuelViewModel(FuelCost cost, PriceBook book) : ObservableObject
{
    private FuelCost cost = cost;

    public GameItem Item { get; } = cost.Fuel.ToItem();
    public int Id => cost.Fuel.Id;
    public string RechargeText => French.Number(cost.Fuel.Recharge);
    public string CapText => cost.Fuel.Cap is { } cap ? $"jusqu’à {French.Number(cap)}" : "jusqu’au max.";
    public string CostText => cost.PerTenThousand is { } kamas ? French.Money(kamas) : "–";
    public string TierText => cost.Tier is { } kamas ? French.Money(kamas) : "–";
    public string? BestText => !cost.IsBestOfTier ? null : cost.Fuel.Cap is null ? "Meilleur jusqu’au max." : "Meilleur du palier";

    public long? Price
    {
        get => book.Get(Item);
        set => book.Set(Item, value);
    }

    public void Show(FuelCost latest)
    {
        if (latest == cost) return;
        cost = latest;
        OnPropertyChanged(string.Empty);
    }
}

public sealed partial class FuelsViewModel : ObservableObject
{
    private readonly PriceBook book;

    public FuelsViewModel(PriceStore prices, PriceBook book)
    {
        this.book = book;
        Gauge = Gauges[0];
        prices.Changed += Refresh;
    }

    public IReadOnlyList<string> Gauges { get; } = [.. GameData.BreedingFuels.Select(fuel => fuel.Gauge).Distinct()];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PricedText))]
    public partial IReadOnlyList<FuelViewModel> Fuels { get; private set; } = [];

    [ObservableProperty]
    public partial string Gauge { get; set; }

    public string PricedText => $"{Fuels.Count(fuel => fuel.Price is not null)} / {Fuels.Count} prix renseignés";

    partial void OnGaugeChanged(string value) => Fuels = [.. Costs().Select(cost => new FuelViewModel(cost, book))];

    private void Refresh()
    {
        foreach (var (fuel, cost) in Fuels.Zip(Costs())) fuel.Show(cost);
        OnPropertyChanged(nameof(PricedText));
    }

    private IReadOnlyList<FuelCost> Costs() => FuelCost.Compare([.. GameData.BreedingFuels.Where(fuel => fuel.Gauge == Gauge)], book.Get);
}
