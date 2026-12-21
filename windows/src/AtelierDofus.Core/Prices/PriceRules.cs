using System.Globalization;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.Prices;

public static class PriceRules
{
    public const long HighestPrice = 1_000_000_000_000_000;

    public static long? Parse(string? typed)
    {
        var compact = string.Concat((typed ?? "").Where(character => !char.IsWhiteSpace(character)));
        var comma = compact.IndexOf(',');
        if (comma >= 0) compact = $"{compact[..comma]}.{compact[(comma + 1)..]}";
        return double.TryParse(compact, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? ToWholeKamas(value) : null;
    }

    public static long? ToWholeKamas(double? price) =>
        price is > 0 and <= HighestPrice ? Math.Max(1, (long)Math.Floor(price.Value + 0.5)) : null;

    public static long? FromReading(AuctionReading reading, long itemId)
    {
        if (GameData.IsBreedingFuel(itemId)) return ToWholeKamas(reading.Lots.FirstOrDefault(lot => lot.Quantity == 1)?.TotalPrice);
        var fromLots = ToWholeKamas(reading.PracticalAverageUnitPrice);
        return GameData.IsRune(itemId) ? fromLots : fromLots ?? ToWholeKamas(reading.DisplayedAveragePrice);
    }
}
