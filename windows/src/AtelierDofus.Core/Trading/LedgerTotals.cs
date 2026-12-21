namespace AtelierDofus.Core.Trading;

public sealed record LedgerTotals(double Spent, double CraftCost, double Smithmagic, double Bought, double NetRevenue, double RuneValue, int RuneMissing, double Fees, double Stock, double StockValue, int Unpriced)
{
    public double Income => NetRevenue + RuneValue;
    public double Balance => Income - Spent;

    public static LedgerTotals Of(IReadOnlyList<ItemLedger> ledgers, Func<long, long?> readPrice)
    {
        var totals = new LedgerTotals(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        foreach (var ledger in ledgers)
        {
            var price = ledger.ItemId is { } id ? readPrice(id) : null;
            totals = new(
                totals.Spent + ledger.Spent,
                totals.CraftCost + ledger.CraftCost,
                totals.Smithmagic + ledger.Smithmagic,
                totals.Bought + ledger.Bought,
                totals.NetRevenue + ledger.NetRevenue,
                totals.RuneValue + ledger.RuneValue,
                totals.RuneMissing + ledger.RuneMissing,
                totals.Fees + ledger.Fees,
                totals.Stock + ledger.Stock,
                totals.StockValue + ledger.Stock * (price ?? 0),
                totals.Unpriced + (ledger.Stock > 0 && price is null ? 1 : 0));
        }
        return totals;
    }
}
