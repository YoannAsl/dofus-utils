using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Trading;

public sealed record SeenSale(GameSaleRow Row, string Date, SessionItem Item);

public sealed record GameSaleMatch(IReadOnlyList<GameSale> Sales, IReadOnlyList<Trade> Trades, int Doubtful)
{
    private static readonly TimeSpan LongestDelayBeforeNoting = TimeSpan.FromDays(7);
    private const int MostMisreadDigits = 2;
    private static readonly string[] LookAlikeDigits = ["17", "14", "38", "56", "68", "08", "06", "09", "35", "58", "89"];

    public static GameSaleMatch Nothing { get; } = new([], [], 0);

    public IReadOnlyList<GameSale> Added { get; } = In(Sales, GameSaleState.Added);
    public IReadOnlyList<GameSale> AlreadyNoted { get; } = In(Sales, GameSaleState.AlreadyNoted);
    public IReadOnlyList<GameSale> Waiting { get; } = In(Sales, GameSaleState.Waiting);

    public static bool HasNew(IReadOnlyList<SeenSale> seen, IReadOnlyList<GameSale> known) => seen.GroupBy(sale => sale.Row).Any(same => same.Count() > known.Count(sale => sale.Row == same.Key));

    public static GameSaleMatch Between(IReadOnlyList<SeenSale> seen, bool showsWholeList, IReadOnlyList<GameSale> known, LogContent log)
    {
        var (first, last) = seen.Count == 0 ? ("", "") : (seen.Min(sale => sale.Row.SoldAt)!, seen.Max(sale => sale.Row.SoldAt)!);
        var missing = known
            .GroupBy(sale => sale.Row)
            .Where(same => showsWholeList || (string.CompareOrdinal(same.Key.SoldAt, first) >= 0 && string.CompareOrdinal(same.Key.SoldAt, last) <= 0))
            .Where(same => same.Count() > seen.Count(visible => visible.Row == same.Key))
            .Select(same => same.Key)
            .ToList();
        var sales = new List<GameSale>();
        var trades = new List<Trade>();
        var doubtful = 0;
        var linked = known.Select(sale => sale.TradeId).OfType<string>().ToHashSet();
        foreach (var same in seen.GroupBy(sale => sale.Row).OrderBy(group => group.Key.SoldAt, StringComparer.Ordinal))
        {
            var before = known.Where(sale => sale.Row == same.Key).ToDictionary(sale => sale.Copy);
            foreach (var (copy, sale) in same.Index())
            {
                var earlier = before.GetValueOrDefault(copy);
                if (earlier is not null and not { State: GameSaleState.Waiting }) continue;
                if (earlier is null && missing.Exists(other => MayBeMisread(sale.Row, other)))
                {
                    doubtful++;
                    continue;
                }
                var found = new GameSale(sale.Row, copy, sale.Date, sale.Item, GameSaleState.Waiting, null);
                if (NotedByHand(sale, log.Trades, linked) is { } noted)
                {
                    linked.Add(noted.Id);
                    sales.Add(found with { State = GameSaleState.AlreadyNoted, TradeId = noted.Id });
                }
                else if (earlier is null && found.ToTrade(Guid.NewGuid().ToString()) is var trade && ComesFromStock(trade, [.. log.Trades, .. trades], log.Shatters))
                {
                    trades.Add(trade);
                    sales.Add(found with { State = GameSaleState.Added, TradeId = trade.Id });
                }
                else if (earlier is null)
                {
                    sales.Add(found);
                }
            }
        }
        return new(sales, trades, doubtful);
    }

    private static IReadOnlyList<GameSale> In(IReadOnlyList<GameSale> sales, GameSaleState state) => [.. sales.Where(sale => sale.State == state)];

    private static Trade? NotedByHand(SeenSale sale, IEnumerable<Trade> trades, HashSet<string> linked)
    {
        if (SiteDate.Parse(sale.Date) is not { } sold) return null;
        return trades
            .Where(trade => trade.Kind == TradeKind.Sale && trade.ItemId == sale.Row.ItemId && trade.Quantity == sale.Row.Quantity && trade.Amount == sale.Row.Amount && !linked.Contains(trade.Id))
            .Select(trade => (Trade: trade, Delay: SiteDate.Parse(trade.Date) - sold))
            .Where(noted => noted.Delay >= TimeSpan.Zero && noted.Delay <= LongestDelayBeforeNoting)
            .OrderBy(noted => noted.Delay)
            .Select(noted => noted.Trade)
            .FirstOrDefault();
    }

    private static bool ComesFromStock(Trade sale, IReadOnlyList<Trade> trades, IReadOnlyList<Shatter> shatters)
    {
        var ofItem = trades.Where(trade => trade.ItemId == sale.ItemId).ToList();
        var shattered = shatters.Where(shatter => shatter.ItemId == sale.ItemId).ToList();
        return StockOf([.. ofItem, sale], shattered) == StockOf(ofItem, shattered) - sale.Quantity;
    }

    private static double StockOf(IReadOnlyList<Trade> trades, IReadOnlyList<Shatter> shatters) => ItemLedger.Summarize(trades, shatters).Sum(ledger => ledger.Stock);

    private static bool MayBeMisread(GameSaleRow read, GameSaleRow known)
    {
        return read.ItemId == known.ItemId && read.Quantity == known.Quantity && DifferByLookAlikes($"{read.SoldAt} {read.Amount}", $"{known.SoldAt} {known.Amount}");
    }

    internal static bool DifferByLookAlikes(string one, string other)
    {
        if (one.Length != other.Length) return false;
        var differences = one.Zip(other).Where(pair => pair.First != pair.Second).ToList();
        return differences.Count is > 0 and <= MostMisreadDigits && differences.TrueForAll(pair => LookAlikeDigits.Any(digits => digits.Contains(pair.First) && digits.Contains(pair.Second)));
    }
}
