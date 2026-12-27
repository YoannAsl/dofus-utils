using System.Text;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Items;

public sealed record IndexedItem(int Id, string Name, int? Level, int? IconId, bool HasRecipe, bool IsTradable, int? TypeId = null)
{
    public GameItem ToItem() => new(Id, Name, Level, TypeId, HasRecipe: HasRecipe, IconUrl: IconId is { } icon and > 0 ? DofusDbClient.IconUrl(icon) : null);
}

public sealed partial class ItemNameIndex
{
    private const int LeadOverTheNextName = 2;
    private const int ShortestCutName = 12;
    private const int FarthestSuggestion = 16;

    private readonly Entry[] entries;
    private readonly Dictionary<string, Entry> entryByKey;

    public ItemNameIndex(IEnumerable<IndexedItem> items)
    {
        entries = [.. items
            .GroupBy(item => KeyOf(item.Name))
            .Where(group => group.Key.Length > 0)
            .Select(group => new Entry(group.Key, DigitsOf(group.Key), Prefer(group)))];
        entryByKey = entries.ToDictionary(entry => entry.Key);
    }

    public static string KeyOf(string name)
    {
        var plain = GameText.Normalize(name).Replace("œ", "oe").Replace("æ", "ae");
        var key = new StringBuilder(plain.Length);
        foreach (var character in plain)
        {
            if (char.IsAsciiLetterOrDigit(character)) key.Append(character);
        }
        return key.ToString();
    }

    public static bool IsCut(string name) => CutMark().IsMatch(name);

    public static bool MayBeSameName(string one, string other)
    {
        var (shorter, longer) = KeyOf(one).Length <= KeyOf(other).Length ? (one, other) : (other, one);
        var (key, wanted) = (KeyOf(shorter), KeyOf(longer));
        if (key.Length == 0) return false;
        var isCut = IsCut(shorter);
        var digits = DigitsOf(key);
        if (!(isCut ? DigitsOf(wanted).StartsWith(digits, StringComparison.Ordinal) : DigitsOf(wanted) == digits)) return false;
        var tolerance = ToleranceFor(key.Length);
        var (whole, prefix) = new NameDistance(key).To(wanted, tolerance);
        return (isCut ? prefix : whole) <= tolerance;
    }

    public bool KnowsTypes => entries.Any(entry => entry.Items.Any(item => item.TypeId is not null));

    public IReadOnlyList<GameItem> Search(string name, int count, Func<IndexedItem, bool> isWanted)
    {
        var pattern = NamePatterns.Market(name);
        if (pattern.Length == 0) return [];
        var search = new Regex(pattern);
        var typed = KeyOf(name);
        return [.. entries
            .SelectMany(entry => entry.Items, (entry, item) => (entry.Key, Item: item))
            .Where(found => isWanted(found.Item) && search.IsMatch(GameText.Normalize(found.Item.Name)))
            .OrderByDescending(found => found.Key == typed)
            .ThenByDescending(found => found.Key.StartsWith(typed, StringComparison.Ordinal))
            .ThenByDescending(found => found.Item.Level)
            .ThenBy(found => found.Item.Id)
            .Take(count)
            .Select(found => found.Item.ToItem())];
    }

    public IReadOnlyList<string> NamesWithIcon(int iconId, int otherThanId) =>
        [.. entries.SelectMany(entry => entry.Items).Where(item => item.IconId == iconId && item.Id != otherThanId).Select(item => item.Name).Distinct()];

    public GameItem? Recognize(string read, int? level = null)
    {
        var key = KeyOf(read);
        if (key.Length == 0) return null;
        if (CutMark().IsMatch(read)) return RecognizeCut(KeyOf(WithoutStrayDigits(read)), ToleranceFor(key.Length), level);
        if (entryByKey.TryGetValue(key, out var exact)) return IsProbablyAnotherItem(exact, level) ? null : exact.OnlyItem;

        key = KeyOf(WithoutStrayDigits(read));
        var tolerance = ToleranceFor(key.Length);
        var fitting = Near(key, tolerance + LeadOverTheNextName, isCut: false);
        if (fitting.Count == 0) return key.Length >= ShortestCutName ? RecognizeCut(key, 0, level) : null;
        if (BestOf(fitting, key, tolerance, isCut: false) is not { } best || !HasLevel(best.Entry, level)) return null;
        var couldBeCut = key.Length >= ShortestCutName && Near(key, best.Distance, isCut: true).Any(other => other.Entry != best.Entry && other.Entry.Key.Length > key.Length);
        return couldBeCut ? null : best.Entry.OnlyItem;
    }

    public IReadOnlyList<GameItem> Closest(string read, int count)
    {
        var isCut = CutMark().IsMatch(read);
        var key = KeyOf(read);
        if (key.Length == 0) return [];
        var distanceFromRead = new NameDistance(key);
        return [.. entries
            .Select(entry => (Entry: entry, Distance: DistanceForSuggestion(distanceFromRead, key, entry, isCut)))
            .Where(found => found.Distance <= FarthestSuggestion && found.Distance < key.Length)
            .OrderBy(found => found.Distance)
            .ThenBy(found => found.Entry.Key.Length)
            .SelectMany(found => found.Entry.Items)
            .Take(count)
            .Select(item => item.ToItem())];
    }

    private static int DistanceForSuggestion(NameDistance distanceFromRead, string key, Entry entry, bool isCut)
    {
        var (whole, prefix) = distanceFromRead.To(entry.Key, FarthestSuggestion);
        if (isCut) return prefix;
        if (entry.Key.Contains(key, StringComparison.Ordinal)) return Math.Min(whole, NameDistance.Edit * 2);
        return Math.Min(whole, prefix + NameDistance.Edit * 2);
    }

    private static int ToleranceFor(int length) => length switch
    {
        < 5 => 0,
        < 8 => NameDistance.Confusion,
        < 14 => NameDistance.Edit,
        _ => NameDistance.Edit * 2,
    };

    private GameItem? RecognizeCut(string key, int tolerance, int? level)
    {
        var fitting = Near(key, tolerance + LeadOverTheNextName, isCut: true).Where(found => HasLevel(found.Entry, level)).ToList();
        return BestOf(fitting, key, tolerance, isCut: true)?.Entry.OnlyItem;
    }

    private bool IsProbablyAnotherItem(Entry exact, int? level) =>
        !HasLevel(exact, level)
        && (entries.Any(entry => entry != exact && entry.Key.StartsWith(exact.Key, StringComparison.Ordinal) && HasLevel(entry, level))
            || Near(exact.Key, NameDistance.Edit * 2, isCut: false).Any(other => other.Entry != exact && HasLevel(other.Entry, level)));

    private static bool HasLevel(Entry entry, int? level) => level is null || entry.Items.Any(item => item.Level is null || item.Level == level);

    private static Match? BestOf(List<Match> fitting, string key, int tolerance, bool isCut)
    {
        if (fitting.Count == 0) return null;
        var best = fitting.MinBy(found => found.Distance);
        if (best.Distance > tolerance || !(isCut ? best.Entry.Digits.StartsWith(DigitsOf(key), StringComparison.Ordinal) : best.Entry.Digits == DigitsOf(key))) return null;
        return fitting.Any(other => other.Entry != best.Entry && other.Distance < best.Distance + LeadOverTheNextName) ? null : best;
    }

    private List<Match> Near(string key, int limit, bool isCut)
    {
        var found = new List<Match>();
        var distanceFromRead = new NameDistance(key);
        foreach (var entry in entries)
        {
            var extra = entry.Key.Length - key.Length;
            if (-extra > limit || (!isCut && extra > limit)) continue;
            var measured = distanceFromRead.To(entry.Key, limit);
            var distance = isCut ? measured.Prefix : measured.Whole;
            if (distance <= limit) found.Add(new(entry, distance));
        }
        return found;
    }

    private static string WithoutStrayDigits(string read) => LoneOne().Replace(LoneZero().Replace(read, "o"), "l");

    private static string DigitsOf(string key) => string.Concat(key.Where(char.IsAsciiDigit));

    private static IndexedItem[] Prefer(IEnumerable<IndexedItem> sameName)
    {
        var items = sameName.ToArray();
        var tradable = items.Where(item => item.IsTradable).ToArray();
        return tradable.Length > 0 ? tradable : items;
    }

    private sealed record Entry(string Key, string Digits, IndexedItem[] Items)
    {
        public GameItem? OnlyItem => Items is [{ IsTradable: true } only] ? only.ToItem() : null;
    }

    private readonly record struct Match(Entry Entry, int Distance);

    [GeneratedRegex(@"\s*(?:\.{2,}|…)\s*$")]
    private static partial Regex CutMark();

    [GeneratedRegex(@"(?<=\p{L})0(?=\p{L})")]
    private static partial Regex LoneZero();

    [GeneratedRegex(@"(?<=\p{L})1(?=\p{L})")]
    private static partial Regex LoneOne();
}
