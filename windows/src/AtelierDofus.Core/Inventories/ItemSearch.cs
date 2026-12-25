namespace AtelierDofus.Core.Inventories;

public sealed record FoundItem(string Character, ItemPlace Place, SeenItem Item, bool IsSure);

public static class ItemSearch
{
    private const double SureLikeness = 0.955;
    private const double SureTint = 24;
    private const double PossibleTint = 60;
    private const double PossibleLikeness = 0.8;

    public static IReadOnlyList<FoundItem> Find(ItemIcon icon, IEnumerable<CharacterItems> characters) =>
        [.. characters
            .SelectMany(character => character.Lists.GroupBy(list => list.Place).SelectMany(place => FindIn(icon, character.Character, place)))
            .OrderByDescending(found => found.IsSure)
            .ThenBy(found => found.Character, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(found => found.Place)];

    private static IEnumerable<FoundItem> FindIn(ItemIcon icon, string character, IGrouping<ItemPlace, ItemList> place)
    {
        var tabs = place.AsParallel().AsOrdered()
            .Select(list => list.Items.Select(item => (Item: item, Match: icon.Match(item.Picture))).Where(found => found.Match.Likeness >= PossibleLikeness && found.Match.TintDifference <= PossibleTint).ToList())
            .Where(matches => matches.Count > 0)
            .ToList();
        var isSure = tabs.Exists(matches => matches.Exists(IsSure));
        return tabs
            .Select(matches => isSure ? matches.FindAll(IsSure) : matches)
            .Where(matches => matches.Count > 0)
            .OrderByDescending(matches => matches.Max(match => match.Item.SeenAt))
            .Take(1)
            .SelectMany(matches => matches)
            .Select(match => new FoundItem(character, place.Key, match.Item, IsSure(match)));

        static bool IsSure((SeenItem Item, IconMatch Match) found) => found.Match.Likeness >= SureLikeness && found.Match.TintDifference <= SureTint;
    }
}
