using AtelierDofus.Core.Storage;

namespace AtelierDofus.Core.Trading;

public sealed record ShatterOutcome(double Cost, double Value, int Missing)
{
    public double Profit => Value - Cost;

    public static ShatterOutcome Of(Shatter shatter) => Of(shatter.UnitCost, shatter.Quantity, shatter.Runes);

    public static ShatterOutcome Of(double unitCost, double quantity, IReadOnlyList<ShatterRune> runes)
    {
        var value = 0.0;
        var missing = 0;
        foreach (var rune in runes)
        {
            if (rune.Price is { } price) value += price * rune.Quantity;
            else missing++;
        }
        return new(unitCost * quantity, value, missing);
    }
}
