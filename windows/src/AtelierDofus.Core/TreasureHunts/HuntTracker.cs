using System.Net.Http;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.TreasureHunts;

public enum PositionSource
{
    DofusDb,
    Player,
    PlayerAside,
    Assumed,
    Typed,
}

public sealed record TrackedLine(string Name, HuntDirection? Direction, bool IsFound, MapPosition? Position = null, int? Distance = null, PositionSource? Source = null, DateTimeOffset? OutdatedSince = null);

public abstract record HuntAdvice
{
    public sealed record GoTo(string Clue, HuntDirection Direction, MapPosition From, MapPosition Target, int Distance, bool IsAssumed, MapPosition? AsideStart, DateTimeOffset? OutdatedSince) : HuntAdvice;

    public sealed record LookAround(string Clue, HuntDirection Direction, MapPosition? From, bool IsCreature, MapPosition? AsideStart = null) : HuntAdvice;

    public sealed record PositionNeeded(int Line, string Clue, MapPosition? Expected, MapPosition? Player) : HuntAdvice;

    public sealed record ArrowUnread(string Clue) : HuntAdvice;

    public sealed record StateUnknown(int Line, string Clue) : HuntAdvice;

    public sealed record AttemptFailed(int AttemptsLeft) : HuntAdvice;

    public sealed record NoAnswer : HuntAdvice;

    public sealed record AllFound : HuntAdvice;

    public sealed record Fight : HuntAdvice;
}

public sealed record HuntProgress(HuntPanel Panel, IReadOnlyList<TrackedLine> Lines, HuntAdvice Advice);

public sealed class HuntTracker(ClueBook book)
{
    private const string Creature = "phorreur";

    private readonly Dictionary<int, MapPosition> typed = [];
    private readonly Dictionary<int, MapPosition> seenWhenFound = [];
    private readonly Dictionary<int, MapPosition> assumed = [];
    private HuntPanel? panel;
    private MapPosition? lastSeen;
    private bool hasFailed;

    public HuntPanel? Panel => panel;

    public void Observe(HuntPanel seen, MapPosition? player)
    {
        if (panel is not { } before || !IsSameStep(before, seen))
        {
            StartOver(seen, player);
            return;
        }
        for (var line = 0; line < Math.Max(before.Lines.Count, seen.Lines.Count); line++)
        {
            if (line >= seen.Lines.Count || line < before.Lines.Count && (!IsSameClue(before.Lines[line], seen.Lines[line]) || before.Lines[line].IsFound && !seen.Lines[line].IsFound))
            {
                ForgetFrom(line);
                break;
            }
        }
        var found = before.CurrentLine is { } current && current < seen.Lines.Count && seen.Lines[current].IsFound ? current : (int?)null;
        if (found is { } justFound && player is { } position) seenWhenFound[justFound] = position;
        lastSeen = found is null ? player ?? lastSeen : player;
        hasFailed = !JustConfirmsAll(before, seen) && (hasFailed || seen.AttemptsLeft < before.AttemptsLeft);
        panel = seen;
    }

    public void Correct(int line, MapPosition position)
    {
        ForgetFrom(line + 1);
        typed[line] = position;
        hasFailed = false;
    }

    public MapPosition? PlayerAround(int line) =>
        seenWhenFound.TryGetValue(line, out var clicked) ? clicked
        : assumed.TryGetValue(line, out var atStart) ? atStart
        : line == panel?.Lines.Index().LastOrDefault(tracked => tracked.Item.IsFound, (-1, null!)).Index ? lastSeen
        : null;

    public async Task<HuntProgress?> AdviseAsync(CancellationToken cancellation = default)
    {
        if (panel is not { } seen) return null;
        var lines = new List<TrackedLine>();
        foreach (var line in seen.Lines) lines.Add(new(French.WithCurlyApostrophes(await book.KnownNameAsync(line, cancellation) ?? line.Text), line.Direction, line.IsFound));
        try
        {
            return new(seen, lines, await DecideAsync(seen, lines, cancellation));
        }
        catch (HttpRequestException)
        {
            return new(seen, lines, WithoutDofusDb(seen, lines));
        }
    }

    private async Task<HuntAdvice> DecideAsync(HuntPanel seen, List<TrackedLine> lines, CancellationToken cancellation)
    {
        if (seen.IsFight) return new HuntAdvice.Fight();
        if (seen.Lines.Index().Any(IsDoubtful)) return Doubt(seen, lines);
        if (hasFailed || seen.CurrentLine is null)
        {
            try
            {
                await SolveAsync(seen, lines, seen.CurrentLine ?? lines.Count, cancellation);
            }
            catch (HttpRequestException)
            {
            }
            return hasFailed ? new HuntAdvice.AttemptFailed(seen.AttemptsLeft ?? 0) : new HuntAdvice.AllFound();
        }

        var current = seen.CurrentLine.Value;
        if (await SolveAsync(seen, lines, current, cancellation) is { } needed) return needed;
        var from = current == 0 ? seen.Start : lines[current - 1].Position!.Value;
        var isAssumed = lines.Take(current).Any(line => line.Source == PositionSource.Assumed);
        var asideStart = lines.Take(current).Reverse().TakeWhile(line => line.Source != PositionSource.Typed).FirstOrDefault(line => line.Source == PositionSource.PlayerAside)?.Position;
        if (seen.Lines[current].Direction is not { } direction) return new HuntAdvice.ArrowUnread(lines[current].Name);
        if (IsCreature(seen.Lines[current])) return new HuntAdvice.LookAround(lines[current].Name, direction, from, IsCreature: true, asideStart);

        lines[current] = await FindAsync(lines[current], seen.Lines[current], from, cancellation);
        var name = lines[current].Name;
        if (lines[current].Position is not { } position) return new HuntAdvice.LookAround(name, direction, from, IsCreature: false, asideStart);
        var outdated = lines.Take(current + 1).Min(line => line.OutdatedSince);
        return new HuntAdvice.GoTo(name, direction, from, position, lines[current].Distance!.Value, isAssumed, asideStart, outdated);
    }

    private static HuntAdvice WithoutDofusDb(HuntPanel seen, List<TrackedLine> lines) =>
        seen.CurrentLine is { } current && seen.Lines[current].Direction is { } direction && IsCreature(seen.Lines[current])
            ? new HuntAdvice.LookAround(lines[current].Name, direction, null, IsCreature: true)
            : new HuntAdvice.NoAnswer();

    private static bool JustConfirmsAll(HuntPanel before, HuntPanel now) =>
        now.Lines.Count(line => line.IsFound) >= before.Lines.Count(line => line.IsFound)
        && now.Lines.Where(line => line.IsFound).All(line => line.Marker == HuntMarker.Blue)
        && now.Lines.Count(line => line.Marker == HuntMarker.Blue) > before.Lines.Count(line => line.Marker == HuntMarker.Blue);

    private bool IsDoubtful((int Index, HuntLine Item) line) => line.Item.IsUnusual && !typed.Keys.Any(corrected => corrected >= line.Index);

    private HuntAdvice Doubt(HuntPanel seen, List<TrackedLine> lines)
    {
        var line = seen.Lines.Index().First(IsDoubtful).Index;
        return new HuntAdvice.StateUnknown(line, lines[line].Name);
    }

    private async Task<HuntAdvice?> SolveAsync(HuntPanel seen, List<TrackedLine> lines, int count, CancellationToken cancellation)
    {
        var from = seen.Start;
        for (var at = 0; at < count; at++)
        {
            var line = seen.Lines[at];
            if (typed.TryGetValue(at, out var position))
            {
                lines[at] = lines[at] with { Position = position, Source = PositionSource.Typed };
                from = position;
                continue;
            }
            var found = IsCreature(line) || line.Direction is null ? lines[at] : await FindAsync(lines[at], line, from, cancellation);
            var (name, expected) = (found.Name, found.Position);
            lines[at] = lines[at] with { Name = name };
            var player = OnTheWay(seenWhenFound, at, from, line.Direction);
            if (expected is not null && player is not null && expected != player) return new HuntAdvice.PositionNeeded(at, name, expected, player);
            var supposed = OnTheWay(assumed, at, from, line.Direction);
            var aside = MostlyOnTheWay(at, from, line.Direction);
            if ((expected ?? player ?? aside ?? supposed) is not { } known) return new HuntAdvice.PositionNeeded(at, name, null, PlayerAround(at));
            var source = expected is not null ? PositionSource.DofusDb : player is not null ? PositionSource.Player : aside is not null ? PositionSource.PlayerAside : PositionSource.Assumed;
            lines[at] = found with { Position = known, Source = source };
            from = known;
        }
        return null;
    }

    private async Task<TrackedLine> FindAsync(TrackedLine tracked, HuntLine line, MapPosition from, CancellationToken cancellation)
    {
        var answer = await book.FindNearestAsync(line, from, line.Direction!.Value, cancellation);
        return tracked with
        {
            Name = answer.Name is { } name ? French.WithCurlyApostrophes(name) : tracked.Name,
            Position = answer.Position,
            Distance = answer.Distance,
            Source = answer.Position is null ? null : PositionSource.DofusDb,
            OutdatedSince = answer.OutdatedSince,
        };
    }

    private static MapPosition? OnTheWay(Dictionary<int, MapPosition> positions, int line, MapPosition from, HuntDirection? direction) =>
        direction is { } way && positions.TryGetValue(line, out var position) && from.MapsTo(position, way) is not null ? position : null;

    private MapPosition? MostlyOnTheWay(int line, MapPosition from, HuntDirection? direction) =>
        direction is { } way && seenWhenFound.TryGetValue(line, out var position) && from.IsMostlyTowards(position, way) ? position : null;

    private static bool IsCreature(HuntLine line) => line.Readings.Any(reading => EditDistance.Between(ItemNameIndex.KeyOf(reading.Split(' ')[0]), Creature) <= 2);

    private static bool IsSameStep(HuntPanel before, HuntPanel now) =>
        (before.Step, before.Steps, before.Start) == (now.Step, now.Steps, now.Start)
        && before.IsFight == now.IsFight
        && !(now.AttemptsLeft > before.AttemptsLeft)
        && (now.IsFight || IsSameClue(before.Lines[0], now.Lines[0]));

    private static bool IsSameClue(HuntLine before, HuntLine now) => before.HasSameNameAs(now) && (before.Direction == now.Direction || before.Direction is null || now.Direction is null);

    private void StartOver(HuntPanel seen, MapPosition? player)
    {
        ForgetFrom(0);
        lastSeen = player;
        hasFailed = false;
        panel = seen;
        if (player is { } position && (seen.CurrentLine ?? seen.Lines.Count) is > 0 and var found) assumed[found - 1] = position;
    }

    private void ForgetFrom(int first)
    {
        foreach (var positions in new[] { typed, seenWhenFound, assumed })
        {
            foreach (var line in positions.Keys.Where(line => line >= first).ToList()) positions.Remove(line);
        }
    }
}
