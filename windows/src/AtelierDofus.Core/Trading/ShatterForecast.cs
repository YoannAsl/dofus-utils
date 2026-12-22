using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Trading;

public readonly record struct ShatterInput(double Jet, double Weight, double RuneValue, bool IsMalus, bool IsExo, long? Price);

public readonly record struct ShatterYield(double? Runes, double? Kamas);

public readonly record struct ShatterRow(ShatterYield WithoutFocus, ShatterYield WithFocus);

public readonly record struct ShatterOption(int? FocusedLine, double Value);

public sealed record ShatterForecast(IReadOnlyList<ShatterRow> Rows, int Missing, double? TotalWithoutFocus, IReadOnlyList<ShatterOption> Options)
{
    private const double FocusShare = 0.5;

    public ShatterOption? Best => Options.Count > 0 ? Options[0] : null;

    public double? KnownWithoutFocus => TotalWithoutFocus ?? (Rows.Any(row => row.WithoutFocus.Kamas is not null) ? Rows.Sum(row => row.WithoutFocus.Kamas ?? 0) : null);

    public ShatterOption? BestKnown => Best ?? (KnownWithoutFocus is not { } known ? null : Ranked(Rows, known)[0]);

    public static ShatterForecast Of(GameItem item, double coefficient, IEnumerable<ShatterLine> lines, Func<long, long?> readPrice) =>
        Of(item.Level is > 0 and var level ? level : 1, coefficient, [.. lines.Select(line => line.InputAt(readPrice))]);

    public static ShatterForecast Of(int level, double coefficient, IReadOnlyList<ShatterInput> lines)
    {
        var factor = coefficient / 100;
        var pools = lines.Select(line => line.IsMalus ? 0 : 3 * line.Jet * line.Weight * level / 200 + 1).ToList();
        var total = pools.Sum();

        var rows = lines.Zip(pools, (line, pool) =>
        {
            var runeWeight = line.Weight * line.RuneValue;
            return new ShatterRow(
                Yield(line.IsMalus ? null : Rounding.Cents(pool * factor / runeWeight), line.Price),
                Yield(line.IsMalus || line.IsExo ? null : Rounding.Cents((pool + FocusShare * (total - pool)) * factor / runeWeight), line.Price));
        }).ToList();

        var missing = lines.Count(line => line is { IsMalus: false, Price: null });
        if (missing > 0) return new(rows, missing, null, []);
        var withoutFocus = rows.Sum(row => row.WithoutFocus.Kamas ?? 0);
        return new(rows, 0, withoutFocus, Ranked(rows, withoutFocus));
    }

    public static double? BreakEvenCoefficient(long cost, double coefficient, double bestValue) =>
        cost > 0 && coefficient > 0 && bestValue > 0 ? Rounding.Whole(cost * coefficient / bestValue) : null;

    private static IReadOnlyList<ShatterOption> Ranked(IReadOnlyList<ShatterRow> rows, double withoutFocus)
    {
        var focused = rows.Index().Where(row => row.Item.WithFocus.Kamas is not null).Select(row => new ShatterOption(row.Index, row.Item.WithFocus.Kamas!.Value));
        return [.. focused.Prepend(new(null, withoutFocus)).OrderByDescending(option => option.Value)];
    }

    private static ShatterYield Yield(double? runes, long? price) => new(runes, runes is { } count && price is { } unit ? Rounding.Whole(count * unit) : null);
}
