using System.Net.Http;
using AtelierDofus.Core.Items;

namespace AtelierDofus.Core.TreasureHunts;

public sealed record HuntClue(int Id, string Name);

public sealed record HuntMap(MapPosition Position, int Distance, IReadOnlyList<int> Clues)
{
    public static HuntMap? On(MapPosition from, HuntDirection direction, MapPosition position, int? distance, IReadOnlyList<int> clues) =>
        (distance > 0 ? distance : from.MapsTo(position, direction)) is { } maps ? new(position, maps, clues) : null;

    public static bool AreTowards(IReadOnlyList<HuntMap> maps, MapPosition from, HuntDirection direction) => maps.Any(map => from.IsMostlyTowards(map.Position, direction));
}

public sealed record ClueAnswer(string? Name, MapPosition? Position, int? Distance, DateTimeOffset? OutdatedSince);

public sealed class ClueBook(DofusDbClient catalog, ClueArchive archive, TimeProvider? clock = null)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromMinutes(5);

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim oneAtATime = new(1);
    private readonly HashSet<object> askedThisSession = [];
    private (IReadOnlyList<HuntClue> Clues, ItemNameIndex Index)? names;
    private DateTimeOffset nextRefresh;

    public async Task<ClueAnswer> FindNearestAsync(HuntLine line, MapPosition from, HuntDirection direction, CancellationToken cancellation = default)
    {
        await oneAtATime.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            await archive.LoadAsync().ConfigureAwait(false);
            var clues = await AskAsync("clues", archive.Clues, known => Recognize(known, line) is not null, catalog.GetHuntCluesAsync, archive.KeepAsync, cancellation).ConfigureAwait(false);
            if (Recognize(clues.Value, line) is not { } clue) return new(null, null, null, null);

            var maps = await AskAsync(
                (from, direction),
                archive.MapsFrom(from, direction),
                known => NearestWith(clue, known, from, direction) is not null,
                stop => catalog.GetHuntMapsAsync(from, direction, stop),
                answer => archive.KeepAsync(from, direction, answer),
                cancellation).ConfigureAwait(false);
            var oldest = clues.AnsweredAt < maps.AnsweredAt ? clues.AnsweredAt : maps.AnsweredAt;
            var nearest = NearestWith(clue, maps.Value, from, direction);
            return new(clue.Name, nearest?.Position, nearest?.Distance, IsOutdated(oldest) ? oldest : null);
        }
        finally
        {
            oneAtATime.Release();
        }
    }

    public async Task<string?> KnownNameAsync(HuntLine line, CancellationToken cancellation = default)
    {
        await oneAtATime.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            await archive.LoadAsync().ConfigureAwait(false);
            return archive.Clues is { } clues ? Recognize(clues.Value, line)?.Name : null;
        }
        finally
        {
            oneAtATime.Release();
        }
    }

    private async Task<KeptAnswer<T>> AskAsync<T>(object question, KeptAnswer<T>? kept, Func<T, bool> holdsTheClue, Func<CancellationToken, Task<T>> ask, Func<KeptAnswer<T>, Task> keep, CancellationToken cancellation)
    {
        var isUsable = kept is not null && holdsTheClue(kept.Value);
        if (kept is not null && (IsOutdated(kept.AnsweredAt) ? isUsable && clock.GetUtcNow() < nextRefresh : isUsable || askedThisSession.Contains(question))) return kept;
        try
        {
            var answer = new KeptAnswer<T>(await ask(cancellation).ConfigureAwait(false), clock.GetUtcNow());
            askedThisSession.Add(question);
            await keep(answer).ConfigureAwait(false);
            return answer;
        }
        catch (HttpRequestException) when (isUsable)
        {
            nextRefresh = clock.GetUtcNow() + PauseAfterFailure;
            return kept!;
        }
    }

    private bool IsOutdated(DateTimeOffset answeredAt) => (clock.GetUtcNow() - answeredAt).Duration() > Lifetime;

    private HuntClue? Recognize(IReadOnlyList<HuntClue> clues, HuntLine line)
    {
        if (names is not { } known || known.Clues != clues) names = known = (clues, new(clues.Select(clue => new IndexedItem(clue.Id, clue.Name, null, null, HasRecipe: false, IsTradable: true))));
        var found = line.Readings.Select(reading => known.Index.Recognize(reading)).OfType<GameItem>().DistinctBy(clue => clue.Id).ToList();
        return found is [var only] ? new(only.Id, only.Name) : null;
    }

    private static HuntMap? NearestWith(HuntClue clue, IReadOnlyList<HuntMap> maps, MapPosition from, HuntDirection direction) =>
        maps.Where(map => map.Clues.Contains(clue.Id)).MinBy(map => map.Distance) is { } nearest && from.IsMostlyTowards(nearest.Position, direction) ? nearest : null;
}
