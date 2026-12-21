using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Items;

public sealed class MarketItemMatcher(DofusDbClient catalog)
{
    private readonly ConcurrentDictionary<string, IReadOnlyList<GameItem>> matchesForThisSession = new();

    public async Task<IReadOnlyList<GameItem>> FindAsync(string? ocrName, CancellationToken cancellation = default)
    {
        if (string.IsNullOrWhiteSpace(ocrName)) return [];
        if (GameData.FindRuneByOcrName(ocrName) is { } rune) return [rune.ToItem()];
        if (matchesForThisSession.TryGetValue(ocrName, out var known)) return known;

        foreach (var (pattern, prefix) in NamePatterns.ForOcrName(ocrName))
        {
            IReadOnlyList<GameItem> items = FuelsMatching(pattern);
            if (items.Count == 0) items = await catalog.FindBySlugAsync($"^{pattern}{(prefix ? "" : "$")}", cancellation);
            if (items.Count == 0) continue;
            matchesForThisSession[ocrName] = items;
            return items;
        }
        return [];
    }

    private static List<GameItem> FuelsMatching(string pattern)
    {
        foreach (var name in new[] { $"^{pattern}[a-z0-9œæ]*$", $"^{pattern}" })
        {
            var fuels = GameData.BreedingFuels.Where(fuel => Regex.IsMatch(GameText.Normalize(fuel.Name), name)).Select(fuel => fuel.ToItem()).ToList();
            if (fuels.Count > 0) return fuels;
        }
        return [];
    }
}
