using AtelierDofus.Core.Prices;

namespace AtelierDofus.Core.Trading;

public enum ItemUse
{
    Sell,
    Shatter,
}

public sealed record ItemVerdict(Estimate? Sale, Estimate? Shatter, Estimate? Craft, bool CanShatter)
{
    public Estimate? ShatterOverSale => Sale is { } sale ? Shatter?.Minus(sale) : null;

    public ItemUse? Best => !CanShatter && Sale is not null ? ItemUse.Sell
        : ShatterOverSale is not { } difference ? null
        : difference.IsSurelyPositive ? ItemUse.Shatter
        : difference.IsSurelyNegative ? ItemUse.Sell
        : null;

    public Estimate? GainOf(ItemUse use) => Craft is { } craft ? (use == ItemUse.Sell ? Sale : Shatter)?.Minus(craft) : null;

    public Estimate? ShatterGainOver(long cost) => Shatter?.Minus(new(cost));

    public double? BreakEvenCoefficient(long cost, double coefficient) => Shatter is { } shatter ? ShatterForecast.BreakEvenCoefficient(cost, coefficient, shatter.Value) : null;

    public static ItemVerdict Of(long? price, ShatterForecast? shatter, CraftCost? craft, bool canShatter) => new(
        price is { } amount ? new(AfterTax(amount)) : null,
        shatter?.BestKnown is { } best ? new(AfterTax((long)best.Value), shatter.Missing > 0 ? Bound.AtLeast : Bound.Exact) : null,
        craft is null || craft.Missing == craft.Subtotals.Count ? null : new(craft.Total, craft.IsComplete ? Bound.Exact : Bound.AtLeast),
        canShatter);

    private static long AfterTax(long amount) => amount - ItemLedger.TaxOn(amount);
}
