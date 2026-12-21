using AtelierDofus.Core.Items;

namespace AtelierDofus.Core.Smithmagic;

public readonly record struct RuneUse(int RuneId, int Count);

public sealed class RuneStockTracker
{
    private const int MostUnseenUsesOfAnInferredStock = 3;
    private const int LargestInferredStock = 1;
    private const int MostUsesBetweenReadings = 20;

    private static readonly Dictionary<(int Characteristic, int Column), int> RuneOfColumn = GameData.Runes
        .Where(rune => rune.Characteristic > 0)
        .GroupBy(rune => (rune.Characteristic!.Value, rune.Tier - 1))
        .ToDictionary(group => group.Key, group => group.Last().Id);

    private readonly Dictionary<int, Track> tracks = [];

    public IReadOnlyList<RuneUse> Follow(ForgeReading reading)
    {
        var uses = new List<RuneUse>();
        var seen = new HashSet<int>();
        foreach (var row in reading.Rows)
        {
            if (ForgeEffect.Match(row.Label, row.IsPercent) is not { } effect) continue;
            foreach (var (column, stock) in row.Stock.Index())
            {
                if (stock is not { } count || !RuneOfColumn.TryGetValue((effect.Characteristic, column), out var rune) || !seen.Add(rune)) continue;
                var used = Follow(rune, count, reading.IsSettled);
                if (used != 0) uses.Add(new(rune, used));
            }
        }
        return uses;
    }

    public int Follow(int rune, int stock, bool isSettled)
    {
        if (!tracks.TryGetValue(rune, out var before))
        {
            tracks[rune] = new(new(stock, stock));
            return 0;
        }
        var track = before;
        if (track.Pending is { } pending && stock <= pending && !IsJump(pending, stock)) track = track.MoveTo(pending);
        track = IsJump(track.Current.Stock, stock) && !isSettled ? track with { Pending = stock } : track.MoveTo(stock);
        tracks[rune] = track;
        return track.Current.Used - before.Current.Used;
    }

    public void LeaveForge()
    {
        foreach (var rune in tracks.Keys.ToList()) tracks[rune] = tracks[rune] with { Pending = null, IsReopened = true };
    }

    private static bool IsJump(int from, int to) =>
        Math.Abs(from - to) > MostUsesBetweenReadings || (to <= LargestInferredStock && from - to > MostUnseenUsesOfAnInferredStock);

    private readonly record struct Level(int Base, int Stock)
    {
        public int Used => Base - Stock;
    }

    private sealed record Track(Level Current, int? Pending = null, Level? Other = null, bool IsReopened = false)
    {
        public Track MoveTo(int stock)
        {
            var isBackToOtherLevel = Other is { } known && !IsReopened && IsJump(Current.Stock, stock) && stock <= known.Stock && !IsJump(known.Stock, stock);
            if (isBackToOtherLevel) return new(new(Other!.Value.Base, stock), null, Current);
            var isBought = stock > Current.Stock && (IsReopened || stock > Current.Base);
            return isBought ? new(new(Current.Base + stock - Current.Stock, stock), null, Current) : new(Current with { Stock = stock }, null, Other);
        }
    }
}
