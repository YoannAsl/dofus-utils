using System.Text.RegularExpressions;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Smithmagic;

public sealed partial class ForgeItem
{
    private const double MostNameDifference = 0.15;
    private const double LeastSharedRanges = 0.6;
    private const double LeastItemMatch = 0.7;
    private const int IdentifyingRangeCount = 3;

    private readonly Dictionary<int, EffectRange> rangeByCharacteristic;

    private ForgeItem(string name, IEnumerable<EffectRange> ranges)
    {
        Name = name;
        Ranges = [.. ranges.DistinctBy(range => range.Characteristic)];
        rangeByCharacteristic = Ranges.ToDictionary(range => range.Characteristic);
    }

    public static ForgeItem Unread { get; } = new("", []);

    public string Name { get; }
    public IReadOnlyList<EffectRange> Ranges { get; }

    public static ForgeItem Of(ForgeReading reading) => new(reading.Item, RangesOf(reading));

    public static bool IsSameName(string left, string right)
    {
        var (one, other) = (KeyOf(left), KeyOf(right));
        if (one.Length == 0 || other.Length == 0) return false;
        return (double)EditDistance.Between(one, other) / Math.Max(one.Length, other.Length) <= MostNameDifference;
    }

    public static bool IsExactName(string left, string right) => KeyOf(left) == KeyOf(right);

    public bool IsSameAs(ForgeItem other)
    {
        if (Name.Length > 0 && other.Name.Length > 0) return IsSameName(Name, other.Name);
        var shared = Ranges.Where(range => other.rangeByCharacteristic.ContainsKey(range.Characteristic)).ToList();
        return shared.Count == 0 || (double)shared.Count(range => other.rangeByCharacteristic[range.Characteristic] == range) / shared.Count >= LeastSharedRanges;
    }

    public ForgeItem CompletedBy(ForgeItem read) =>
        new(Name.Length > 0 ? Name : read.Name, read.Ranges.Select(range => rangeByCharacteristic.GetValueOrDefault(range.Characteristic, range)).Concat(Ranges));

    public IReadOnlyList<IReadOnlyList<EffectRange>> IdentifyingRanges()
    {
        var distinctive = Ranges.Where(range => range.Min > 0 && range.Max > range.Min).OrderByDescending(range => range.Max).ToList();
        return [.. new[] { 0, 3, 1 }.Where(start => start + IdentifyingRangeCount <= distinctive.Count).Select(start => distinctive.GetRange(start, IdentifyingRangeCount))];
    }

    public GameItem? BestMatch(IReadOnlyList<ItemWithEffects> candidates)
    {
        var scored = candidates.Select(candidate => (candidate.Item, Score: (double)Ranges.Count(candidate.Has) / Ranges.Count)).OrderByDescending(found => found.Score).ToList();
        if (scored.Count == 0 || !(scored[0].Score >= LeastItemMatch) || (scored.Count > 1 && scored[1].Score == scored[0].Score)) return null;
        return scored[0].Item;
    }

    private static IEnumerable<EffectRange> RangesOf(ForgeReading reading)
    {
        foreach (var row in reading.Rows)
        {
            if (row is { Min: { } min, Max: { } max } && ForgeEffect.Match(row.Label, row.IsPercent) is { } effect) yield return new(effect.Characteristic, min, max);
        }
    }

    private static string KeyOf(string name) => Separators().Replace(GameText.Normalize(name), " ").Trim();

    [GeneratedRegex("[^a-z0-9œæ]+")]
    private static partial Regex Separators();
}
