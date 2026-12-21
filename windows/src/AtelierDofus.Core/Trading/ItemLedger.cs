using AtelierDofus.Core.Storage;

namespace AtelierDofus.Core.Trading;

public sealed class ItemLedger
{
    private const double AuctionTax = 0.02;

    private ItemLedger(string key, long? itemId, string itemName, long? iconId, long? level)
    {
        Key = key;
        ItemId = itemId;
        ItemName = itemName;
        IconId = iconId;
        Level = level;
    }

    public string Key { get; }
    public long? ItemId { get; }
    public string ItemName { get; }
    public long? IconId { get; }
    public long? Level { get; }
    public double Crafted { get; private set; }
    public double Sold { get; private set; }
    public double Shattered { get; private set; }
    public double CraftCost { get; private set; }
    public double Smithmagic { get; private set; }
    public double Bought { get; private set; }
    public double Spent { get; private set; }
    public double Revenue { get; private set; }
    public double Fees { get; private set; }
    public double RuneValue { get; private set; }
    public int RuneMissing { get; private set; }
    public double Stock { get; private set; }
    public double StockCost { get; private set; }
    public double MatchedSales { get; private set; }
    public double MatchedMargin { get; private set; }
    public string LastDate { get; private set; } = "";

    public double NetRevenue => Revenue - Fees;
    public double Income => NetRevenue + RuneValue;
    public double Balance => Income - Spent;
    public double? UnitCost => Crafted > 0 ? (CraftCost + Smithmagic) / Crafted : null;
    public double? StockUnitCost => Stock > 0 ? StockCost / Stock : null;
    public double? UnitSale => Sold > 0 ? NetRevenue / Sold : null;
    public double? Margin => MatchedSales > 0 || Shattered > 0 ? MatchedMargin : null;
    public double UncostedSales => Sold - MatchedSales;

    public static long TaxOn(long amount) => (long)Math.Ceiling(amount * AuctionTax);

    public static string KeyOf(long? itemId, string itemName) => itemId is { } id ? $"{id}" : $"name:{itemName}";

    public static IReadOnlyList<ItemLedger> Summarize(IEnumerable<Trade> trades, IEnumerable<Shatter> shatters)
    {
        var events = trades.Select(EventOf).Concat(shatters.Select(EventOf)).OrderBy(happened => happened.Date, StringComparer.Ordinal).ThenBy(happened => happened.Order);
        var byItem = new Dictionary<string, ItemLedger>();
        var inOrder = new List<ItemLedger>();
        foreach (var happened in events)
        {
            var key = KeyOf(happened.Item.ItemId, happened.Item.ItemName);
            if (!byItem.TryGetValue(key, out var ledger))
            {
                byItem[key] = ledger = new(key, happened.Item.ItemId, happened.Item.ItemName, happened.Item.IconId, happened.Item.Level);
                inOrder.Add(ledger);
            }
            happened.Apply(ledger);
            ledger.LastDate = happened.Date;
        }
        return [.. inOrder.OrderByDescending(ledger => ledger.LastDate, StringComparer.Ordinal)];
    }

    private static Event EventOf(Trade trade)
    {
        var item = (trade.ItemId, trade.ItemName, trade.IconId, trade.Level);
        return trade.Kind switch
        {
            TradeKind.Craft => new(trade.Date, 0, item, ledger => ledger.Craft(trade)),
            TradeKind.Smithmagic => new(trade.Date, 1, item, ledger => ledger.Improve(trade)),
            _ => new(trade.Date, 3, item, ledger => ledger.Sell(trade)),
        };
    }

    private static Event EventOf(Shatter shatter) => new(shatter.Date, 2, (shatter.ItemId, shatter.ItemName, shatter.IconId, shatter.Level), ledger => ledger.Shatter(shatter));

    private void Craft(Trade trade)
    {
        Crafted += trade.Quantity;
        CraftCost += trade.Amount;
        Spent += trade.Amount;
        Stock += trade.Quantity;
        StockCost += trade.Amount;
    }

    private void Improve(Trade trade)
    {
        Smithmagic += trade.Amount;
        Spent += trade.Amount;
        StockCost += trade.Amount;
    }

    private void Sell(Trade trade)
    {
        Sold += trade.Quantity;
        Revenue += trade.Amount;
        Fees += trade.Fees;
        var (matched, cost) = TakeFromStock(trade.Quantity);
        if (matched == 0) return;
        MatchedMargin += (double)(trade.Amount - trade.Fees) / trade.Quantity * matched - cost;
        MatchedSales += matched;
    }

    private void Shatter(Shatter shatter)
    {
        var outcome = ShatterOutcome.Of(shatter);
        var (matched, cost) = TakeFromStock(shatter.Quantity);
        var bought = (shatter.Quantity - matched) * shatter.UnitCost;
        Shattered += shatter.Quantity;
        RuneValue += outcome.Value;
        RuneMissing += outcome.Missing;
        Bought += bought;
        Spent += bought;
        MatchedMargin += outcome.Value - cost - bought;
    }

    private (double Matched, double Cost) TakeFromStock(double quantity)
    {
        var matched = Math.Min(quantity, Stock);
        var cost = matched > 0 ? StockCost / Stock * matched : 0;
        StockCost -= cost;
        Stock -= matched;
        return (matched, cost);
    }

    private sealed record Event(string Date, int Order, (long? ItemId, string ItemName, long? IconId, long? Level) Item, Action<ItemLedger> Apply);
}
