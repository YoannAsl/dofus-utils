using AtelierDofus.Core.Items;

namespace AtelierDofus.Core.Prices;

public sealed record RuneAcquisition(long Cost, string Label)
{
    private const int LowerRunesPerRune = 3;

    public static RuneAcquisition? Cheapest(Rune rune, Func<long, long?> readPrice)
    {
        var options = new List<RuneAcquisition>();
        if (readPrice(rune.Id) is { } direct) options.Add(new(direct, "Acheter HDV"));
        var needed = 1;
        for (var tier = rune.Tier - 1; tier >= 1; tier--)
        {
            needed *= LowerRunesPerRune;
            if (GameData.RuneOfTier(rune, tier) is { } lower && readPrice(lower.Id) is { } price) options.Add(new(price * needed, $"Crafter via {needed} {lower.Name}"));
        }
        return options.MinBy(option => option.Cost);
    }
}
