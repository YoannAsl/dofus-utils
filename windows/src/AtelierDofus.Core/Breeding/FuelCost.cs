using AtelierDofus.Core.Items;

namespace AtelierDofus.Core.Breeding;

public sealed record FuelCost(BreedingFuel Fuel, double? PerTenThousand, double? Tier, bool IsBestOfTier)
{
    private const int FullGauge = 200_000;
    private const int ComparedRecharge = 10_000;

    public static IReadOnlyList<FuelCost> Compare(IReadOnlyList<BreedingFuel> fuels, Func<long, long?> priceOf)
    {
        int[] caps = [.. fuels.Select(CapOf).Distinct().Order()];
        double? CostOf(BreedingFuel fuel) => priceOf(fuel.Id) * (double)ComparedRecharge / fuel.Recharge;
        double? TierCostOf(BreedingFuel fuel)
        {
            var width = CapOf(fuel) - caps.LastOrDefault(cap => cap < CapOf(fuel));
            return priceOf(fuel.Id) * Math.Ceiling((double)width / fuel.Recharge);
        }
        var cheapest = fuels.GroupBy(CapOf).ToDictionary(tier => tier.Key, tier => tier.Min(CostOf));
        return [.. fuels.Select(fuel => new FuelCost(fuel, CostOf(fuel), TierCostOf(fuel), CostOf(fuel) is { } cost && cost == cheapest[CapOf(fuel)]))];
    }

    private static int CapOf(BreedingFuel fuel) => fuel.Cap ?? FullGauge;
}
