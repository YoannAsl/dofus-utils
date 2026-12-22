using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Trading;

public sealed record SmithmagicCandidate(GameItem Item, string TypeName, long MinValue, long MaxValue, long RuneUses, double PotentialDensity)
{
    public int Level => Item.Level ?? 0;

    public static SmithmagicCandidate? Of(ItemWithEffects equipment, Rune rune)
    {
        var match = equipment.Effects
            .Where(effect => effect.EffectId == rune.EffectId && (rune.Characteristic is null || effect.Characteristic == rune.Characteristic))
            .Select(effect => new[] { effect.From, effect.To }.Where(value => value > 0).ToList())
            .Where(values => values.Count > 0)
            .MaxBy(values => values.Max());
        if (match is null) return null;
        var uses = Math.Max(1, (long)Math.Floor(match.Max() / Math.Max(rune.Value, 1)));
        return new(equipment.Item, equipment.Item.TypeName ?? $"Type {equipment.Item.TypeId}", match.Min(), match.Max(), uses, uses * rune.Density);
    }
}

public sealed record SmithmagicOffer(SmithmagicCandidate Candidate, long? ItemPrice, long? RuneCost)
{
    private const int DensityToReach = 1000;

    public long? TotalCost => ItemPrice + (RuneCost ?? 0);
    public double? CostPerDensity => TotalCost is { } total && Candidate.PotentialDensity > 0 ? total / Candidate.PotentialDensity * DensityToReach : null;

    public static IReadOnlyList<SmithmagicOffer> Search(IEnumerable<SmithmagicCandidate> candidates, SmithmagicFilter filter, SmithmagicOrder order, long? costOfOneRune, Func<long, long?> readPrice)
    {
        var offers = candidates.Where(filter.Keeps).Select(candidate => new SmithmagicOffer(candidate, readPrice(candidate.Item.Id), costOfOneRune * candidate.RuneUses));
        var sorted = order switch
        {
            SmithmagicOrder.Cost => offers.OrderBy(offer => offer.CostPerDensity ?? double.PositiveInfinity).ThenByDescending(offer => offer.Candidate.RuneUses),
            SmithmagicOrder.Level => offers.OrderBy(offer => offer.Candidate.Level).ThenByDescending(offer => offer.Candidate.RuneUses),
            SmithmagicOrder.Name => offers.OrderBy(offer => offer.Candidate.Item.Name, French.Alphabetical).ThenByDescending(offer => offer.Candidate.RuneUses),
            _ => offers.OrderByDescending(offer => offer.Candidate.RuneUses),
        };
        return [.. sorted.ThenByDescending(offer => offer.Candidate.PotentialDensity).ThenBy(offer => offer.Candidate.Level).ThenBy(offer => offer.Candidate.Item.Name, French.Alphabetical)];
    }
}

public sealed record SmithmagicFilter(int? TypeId = null, long? MinLevel = null, long? MaxLevel = null, string Text = "")
{
    private readonly string wanted = GameText.Normalize(Text);

    public bool Keeps(SmithmagicCandidate candidate) =>
        (TypeId is null || candidate.Item.TypeId == TypeId)
        && !(candidate.Level < MinLevel)
        && !(candidate.Level > MaxLevel)
        && (GameText.Normalize(candidate.Item.Name).Contains(wanted, StringComparison.Ordinal) || GameText.Normalize(candidate.TypeName).Contains(wanted, StringComparison.Ordinal));
}

public enum SmithmagicOrder
{
    Potential,
    Cost,
    Level,
    Name,
}

public sealed record SmithmagicJob(string Label, IReadOnlyList<int> TypeIds)
{
    public static IReadOnlyList<SmithmagicJob> All { get; } =
    [
        new("Tous métiers FM", DofusDbClient.SmithmagicTypeIds),
        new("Joaillomage", [1, 9]),
        new("Cordomage", [10, 11]),
        new("Costumage", [16, 17]),
        new("Forgemage armes", [5, 6, 7, 8, 19, 22, 271]),
        new("Sculptemage", [2, 3, 4]),
        new("Façomage", [82]),
    ];
}
