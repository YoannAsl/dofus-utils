using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.Prices;

public sealed record PriceDoubt(LotOffer Lot, double Reference, bool IsAgainstDisplayedAverage)
{
    private const double GapBetweenLots = 5;
    private const double GapFromAverage = 3;

    public static PriceDoubt? About(AuctionReading reading)
    {
        var cheapestFirst = reading.Lots.OrderBy(lot => lot.UnitPrice).ToList();
        if (cheapestFirst.Count == 0) return null;
        var lot = cheapestFirst[0];
        if (cheapestFirst.Count > 1 && IsFarBelow(lot.UnitPrice, cheapestFirst[1].UnitPrice, GapBetweenLots)) return new(lot, cheapestFirst[1].UnitPrice, false);
        return reading.DisplayedAveragePrice is { } average && IsFarBelow(lot.UnitPrice, average, GapFromAverage) ? new(lot, average, true) : null;
    }

    public static bool AreClose(long price, long other) => !IsFarBelow(price, other, GapFromAverage) && !IsFarBelow(other, price, GapFromAverage);

    private static bool IsFarBelow(double price, double reference, double gap) => reference >= price * gap;
}
