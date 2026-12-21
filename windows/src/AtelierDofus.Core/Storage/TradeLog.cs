using System.Globalization;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.Core.Storage;

public sealed record LogContent(IReadOnlyList<Trade> Trades, IReadOnlyList<Shatter> Shatters, IReadOnlyDictionary<long, double> Coefficients);

public sealed class TradeLog : SharedTables<LogContent>
{
    private readonly PriceStore prices;

    public TradeLog(AtelierDatabase database, PriceStore prices) : base(database)
    {
        this.prices = prices;
        prices.Changed += PriceUnpricedRunes;
        PriceUnpricedRunes();
    }

    public IReadOnlyList<Trade> Trades => Content.Trades;
    public IReadOnlyList<Shatter> Shatters => Content.Shatters;

    public double? CoefficientOf(long itemId) => Content.Coefficients.TryGetValue(itemId, out var coefficient) ? coefficient : null;

    public void Save(Trade trade) => Write(() => Upsert(Database, trade));

    public void Save(Shatter shatter) => Write(() => Upsert(Database, shatter));

    public void SaveCoefficient(long itemId, double coefficient) => Write(() => UpsertCoefficient(Database, itemId, coefficient));

    public void DeleteTrade(string id) => Write(() => Database.Execute("DELETE FROM trades WHERE id = $id", ("$id", id)));

    public void DeleteShatter(string id) => Write(() => Database.Execute("DELETE FROM shatters WHERE id = $id", ("$id", id)));

    protected override LogContent Read() => ReadFrom(Database);

    internal static LogContent ReadFrom(AtelierDatabase database)
    {
        var shatterRunes = database
            .Query("SELECT shatter_id, rune_id, quantity, price FROM shatter_runes ORDER BY shatter_id, position",
                row => (Owner: row.GetString(0), Rune: new ShatterRune(row.GetInt64(1), row.GetInt64(2), row.IsDBNull(3) ? null : row.GetDouble(3))))
            .ToLookup(row => row.Owner, row => row.Rune);
        var tradeRunes = database
            .Query("SELECT trade_id, rune_id, count, unit_price FROM trade_runes ORDER BY trade_id, position",
                row => (Owner: row.GetString(0), Rune: new TradeRune(row.GetInt64(1), row.GetInt64(2), row.GetDouble(3))))
            .ToLookup(row => row.Owner, row => row.Rune);

        return new(
            database.Query("SELECT id, date, kind, item_id, item_name, icon_id, level, quantity, amount, fees FROM trades ORDER BY date DESC, id", row =>
                new Trade(row.GetString(0), row.GetString(1), Enum.Parse<TradeKind>(row.GetString(2), ignoreCase: true), row.GetInt64(3), row.GetString(4), OptionalId(row, 5), OptionalId(row, 6),
                    row.GetInt64(7), row.GetInt64(8), row.GetInt64(9), [.. tradeRunes[row.GetString(0)]])),
            database.Query("SELECT id, date, item_id, item_name, icon_id, level, quantity, unit_cost, coefficient FROM shatters ORDER BY date DESC, id", row =>
                new Shatter(row.GetString(0), row.GetString(1), OptionalId(row, 2), row.GetString(3), OptionalId(row, 4), OptionalId(row, 5), row.GetInt64(6), row.GetInt64(7),
                    row.IsDBNull(8) ? null : row.GetDouble(8), [.. shatterRunes[row.GetString(0)]])),
            database.Query("SELECT item_id, coefficient FROM shatter_coefficients", row => (Id: row.GetInt64(0), Value: row.GetDouble(1))).ToDictionary(row => row.Id, row => row.Value));
    }

    internal static void Upsert(AtelierDatabase database, Shatter shatter)
    {
        database.Execute("DELETE FROM shatters WHERE id = $id", ("$id", shatter.Id));
        database.Execute(
            "INSERT INTO shatters (id, date, item_id, item_name, icon_id, level, quantity, unit_cost, coefficient) VALUES ($id, $date, $itemId, $itemName, $iconId, $level, $quantity, $unitCost, $coefficient)",
            ("$id", shatter.Id), ("$date", shatter.Date), ("$itemId", shatter.ItemId), ("$itemName", shatter.ItemName), ("$iconId", shatter.IconId), ("$level", shatter.Level),
            ("$quantity", shatter.Quantity), ("$unitCost", shatter.UnitCost), ("$coefficient", shatter.Coefficient));
        foreach (var (position, rune) in shatter.Runes.Index())
        {
            database.Execute("INSERT INTO shatter_runes (shatter_id, position, rune_id, quantity, price) VALUES ($id, $position, $runeId, $quantity, $price)",
                ("$id", shatter.Id), ("$position", position), ("$runeId", rune.RuneId), ("$quantity", rune.Quantity), ("$price", rune.Price));
        }
    }

    internal static void Upsert(AtelierDatabase database, Trade trade)
    {
        database.Execute("DELETE FROM trades WHERE id = $id", ("$id", trade.Id));
        database.Execute(
            "INSERT INTO trades (id, date, kind, item_id, item_name, icon_id, level, quantity, amount, fees) VALUES ($id, $date, $kind, $itemId, $itemName, $iconId, $level, $quantity, $amount, $fees)",
            ("$id", trade.Id), ("$date", trade.Date), ("$kind", KindName(trade.Kind)), ("$itemId", trade.ItemId), ("$itemName", trade.ItemName), ("$iconId", trade.IconId), ("$level", trade.Level),
            ("$quantity", trade.Quantity), ("$amount", trade.Amount), ("$fees", trade.Fees));
        foreach (var (position, rune) in trade.Runes.Index())
        {
            database.Execute("INSERT INTO trade_runes (trade_id, position, rune_id, count, unit_price) VALUES ($id, $position, $runeId, $count, $unitPrice)",
                ("$id", trade.Id), ("$position", position), ("$runeId", rune.RuneId), ("$count", rune.Count), ("$unitPrice", rune.UnitPrice));
        }
    }

    internal static void UpsertCoefficient(AtelierDatabase database, long itemId, double coefficient) =>
        database.Execute("INSERT OR REPLACE INTO shatter_coefficients (item_id, coefficient) VALUES ($id, $coefficient)", ("$id", itemId), ("$coefficient", coefficient));

    internal static string KindName(TradeKind kind) => kind.ToString().ToLower(CultureInfo.InvariantCulture);

    internal static long? OptionalId(SqliteDataReader row, int column) => row.IsDBNull(column) ? null : row.GetInt64(column);

    private void PriceUnpricedRunes()
    {
        var known = Shatters.SelectMany(shatter => shatter.Runes).Where(rune => rune.Price is null).Select(rune => rune.RuneId).Distinct().Where(rune => prices.Get(rune) is not null).ToList();
        if (known.Count == 0) return;
        Write(() =>
        {
            foreach (var rune in known) Database.Execute("UPDATE shatter_runes SET price = $price WHERE rune_id = $rune AND price IS NULL", ("$price", prices.Get(rune)), ("$rune", rune));
        });
    }
}
