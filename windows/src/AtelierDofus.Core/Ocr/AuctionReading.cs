namespace AtelierDofus.Core.Ocr;

public sealed record LotOffer(int Quantity, long TotalPrice)
{
    public double UnitPrice => (double)TotalPrice / Quantity;
}

public enum AuctionWarning
{
    TableNotFound,
    QuantitiesAssumed,
    QuantitiesMismatched,
    PriceDigitsMissing,
    PriceMissing,
}

public sealed record AuctionTable(OcrBox LotHeader, OcrBox PriceHeader, int BuyButtons);

public sealed record AuctionReading(
    string? ItemName,
    long? DisplayedAveragePrice,
    IReadOnlyList<LotOffer> Lots,
    IReadOnlyList<AuctionWarning> Warnings,
    AuctionTable? Table)
{
    public bool HasUnreadPrices => Warnings.Contains(AuctionWarning.PriceDigitsMissing) || Warnings.Contains(AuctionWarning.PriceMissing);

    public int? Level { get; init; }

    public string RawText { get; init; } = "";

    public LotOffer? BestLot => Lots.MinBy(lot => lot.UnitPrice);

    public double? WeightedAverageUnitPrice =>
        Lots.Count == 0 ? null : (double)Lots.Sum(lot => lot.TotalPrice) / Lots.Sum(lot => (long)lot.Quantity);

    public double? SimpleAverageUnitPrice => Lots.Count == 0 ? null : Lots.Average(lot => lot.UnitPrice);

    public double? PracticalAverageUnitPrice => PracticalAverage.Of(Lots);

    public bool ShowsBuyButtons => Table is { BuyButtons: > 0 };

    public bool IsClear => !string.IsNullOrEmpty(ItemName) && Lots.Count > 0 && Warnings.Count == 0 && ShowsBuyButtons;

    public bool SameTextAs(AuctionReading other) =>
        ItemName == other.ItemName && DisplayedAveragePrice == other.DisplayedAveragePrice && Lots.SequenceEqual(other.Lots) && Warnings.SequenceEqual(other.Warnings);
}

public static class PracticalAverage
{
    private const double PriceTolerance = 1.03;

    private static readonly Dictionary<int, double> WeightByQuantity = new() { [1] = 0.1, [10] = 1, [100] = 2, [1000] = 2 };

    public static double? Of(IReadOnlyList<LotOffer> lots)
    {
        if (lots.Count == 0) return null;
        var bulkLots = lots.Where(lot => lot.Quantity > 1).ToList();
        var referencePrice = (bulkLots.Count > 0 ? bulkLots : lots).Min(lot => lot.UnitPrice);
        var included = lots.Where(lot => lot.UnitPrice <= referencePrice * PriceTolerance).ToList();
        var weights = included.ConvertAll(lot => WeightByQuantity.GetValueOrDefault(lot.Quantity, 1));
        return included.Zip(weights, (lot, weight) => lot.UnitPrice * weight).Sum() / weights.Sum();
    }
}
