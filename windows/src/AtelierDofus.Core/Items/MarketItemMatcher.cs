using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Items;

public sealed class MarketItemMatcher(DofusDbClient dofusDb, ItemCatalogue catalogue)
{
    private readonly ConcurrentDictionary<string, GameItem?> remoteMatches = new();

    public async Task<GameItem?> RecognizeAsync(string? ocrName, int? level = null, CancellationToken cancellation = default)
    {
        if (string.IsNullOrWhiteSpace(ocrName)) return null;
        if (GameData.FindRuneByOcrName(ocrName) is { } rune) return rune.ToItem();
        if (catalogue.Names is { } names) return await Task.Run(() => names.Recognize(ocrName, level), cancellation);
        return await RecognizeRemotelyAsync(ocrName, cancellation);
    }

    public async Task<IReadOnlyList<GameItem>> FindClosestAsync(string? name, int count, CancellationToken cancellation = default)
    {
        if (string.IsNullOrWhiteSpace(name)) return [];
        if (catalogue.Names is { } names) return await Task.Run(() => names.Closest(name, count), cancellation);
        return [.. (await dofusDb.SearchByNameAsync(name, cancellation)).Take(count)];
    }

    private async Task<GameItem?> RecognizeRemotelyAsync(string ocrName, CancellationToken cancellation)
    {
        if (remoteMatches.TryGetValue(ocrName, out var known)) return known;
        foreach (var (pattern, prefix) in NamePatterns.ForOcrName(ocrName))
        {
            IReadOnlyList<GameItem> items = FuelsMatching(pattern);
            if (items.Count == 0) items = await dofusDb.FindBySlugAsync($"^{pattern}{(prefix ? "" : "$")}", cancellation);
            if (items.Count == 0) continue;
            return remoteMatches[ocrName] = items is [var only] ? only : null;
        }
        return null;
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
