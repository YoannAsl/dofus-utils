using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AtelierDofus.Core.Items;

namespace AtelierDofus.Core.Storage;

public sealed class BackupTransfer(AtelierDatabase database, PriceStore prices, TimeProvider? clock = null)
{
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public void Import(WebBackup backup)
    {
        database.BackUp("avant-import");
        database.InTransaction(() =>
        {
            foreach (var (id, price) in backup.Prices) prices.Upsert(id, price);
            foreach (var (id, coefficient) in backup.ShatterCoefficients)
            {
                database.Execute("INSERT OR REPLACE INTO shatter_coefficients (item_id, coefficient) VALUES ($id, $coefficient)", ("$id", id), ("$coefficient", coefficient));
            }
            foreach (var shatter in backup.Shatters) Write(shatter);
            foreach (var trade in backup.Trades) Write(trade);
        });
        prices.ReloadAfterImport();
    }

    public WebBackup Snapshot()
    {
        prices.PickUpExternalChanges();
        var shatterRunes = database
            .Query("SELECT shatter_id, rune_id, quantity, price FROM shatter_runes ORDER BY shatter_id, position",
                row => (Owner: row.GetString(0), Rune: new ShatterRune(row.GetInt64(1), row.GetInt64(2), row.IsDBNull(3) ? null : row.GetDouble(3))))
            .ToLookup(row => row.Owner, row => row.Rune);
        var tradeRunes = database
            .Query("SELECT trade_id, rune_id, count, unit_price FROM trade_runes ORDER BY trade_id, position",
                row => (Owner: row.GetString(0), Rune: new TradeRune(row.GetInt64(1), row.GetInt64(2), row.GetDouble(3))))
            .ToLookup(row => row.Owner, row => row.Rune);

        long? OptionalId(Microsoft.Data.Sqlite.SqliteDataReader row, int column) => row.IsDBNull(column) ? null : row.GetInt64(column);

        return new(
            new Dictionary<long, long>(prices.All),
            database.Query("SELECT id, date, item_id, item_name, icon_id, level, quantity, unit_cost, coefficient FROM shatters ORDER BY date DESC, id", row =>
                new Shatter(row.GetString(0), row.GetString(1), OptionalId(row, 2), row.GetString(3), OptionalId(row, 4), OptionalId(row, 5), row.GetInt64(6), row.GetInt64(7),
                    row.IsDBNull(8) ? null : row.GetDouble(8), [.. shatterRunes[row.GetString(0)]])),
            database.Query("SELECT item_id, coefficient FROM shatter_coefficients", row => (Id: row.GetInt64(0), Value: row.GetDouble(1))).ToDictionary(row => row.Id, row => row.Value),
            database.Query("SELECT id, date, kind, item_id, item_name, icon_id, level, quantity, amount, fees FROM trades ORDER BY date DESC, id", row =>
                new Trade(row.GetString(0), row.GetString(1), Enum.Parse<TradeKind>(row.GetString(2), ignoreCase: true), row.GetInt64(3), row.GetString(4), OptionalId(row, 5), OptionalId(row, 6),
                    row.GetInt64(7), row.GetInt64(8), row.GetInt64(9), [.. tradeRunes[row.GetString(0)]])));
    }

    public string ExportForWebApp()
    {
        var backup = Snapshot();
        var exportedAt = (clock ?? TimeProvider.System).GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
        var root = new JsonObject
        {
            ["exportedAt"] = exportedAt,
            ["source"] = "Atelier Dofus",
            ["prices"] = PriceMap(backup, GameData.IsRune),
            ["itemPrices"] = PriceMap(backup, id => !GameData.IsRune(id)),
            ["brisages"] = new JsonArray([.. backup.Shatters.Select(ToJson)]),
            ["brisageCoefficients"] = new JsonObject(backup.ShatterCoefficients.Select(entry => KeyValuePair.Create($"{entry.Key}", (JsonNode?)entry.Value))),
            ["trades"] = new JsonArray([.. backup.Trades.Select(ToJson)]),
        };
        return root.ToJsonString(Readable);
    }

    private static JsonObject PriceMap(WebBackup backup, Func<long, bool> belongs) =>
        new(backup.Prices.Where(entry => belongs(entry.Key)).OrderBy(entry => entry.Key).Select(entry => KeyValuePair.Create($"{entry.Key}", (JsonNode?)entry.Value)));

    private static JsonNode ToJson(Shatter shatter) => new JsonObject
    {
        ["id"] = shatter.Id,
        ["date"] = shatter.Date,
        ["itemId"] = shatter.ItemId,
        ["itemName"] = shatter.ItemName,
        ["iconId"] = shatter.IconId,
        ["level"] = shatter.Level,
        ["quantity"] = shatter.Quantity,
        ["unitCost"] = shatter.UnitCost,
        ["coefficient"] = shatter.Coefficient,
        ["runes"] = new JsonArray([.. shatter.Runes.Select(rune => new JsonObject { ["id"] = $"{rune.RuneId}", ["quantity"] = rune.Quantity, ["price"] = rune.Price })]),
    };

    private static JsonNode ToJson(Trade trade)
    {
        var json = new JsonObject
        {
            ["id"] = trade.Id,
            ["date"] = trade.Date,
            ["kind"] = KindName(trade.Kind),
            ["itemId"] = trade.ItemId,
            ["itemName"] = trade.ItemName,
            ["iconId"] = trade.IconId,
            ["level"] = trade.Level,
            ["quantity"] = trade.Quantity,
            ["amount"] = trade.Amount,
            ["fees"] = trade.Fees,
        };
        if (trade.Kind == TradeKind.Smithmagic)
        {
            json["runes"] = new JsonArray([.. trade.Runes.Select(rune => new JsonObject { ["runeId"] = rune.RuneId, ["count"] = rune.Count, ["unitPrice"] = rune.UnitPrice })]);
        }
        return json;
    }

    private static string KindName(TradeKind kind) => kind.ToString().ToLowerInvariant();

    private void Write(Shatter shatter)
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

    private void Write(Trade trade)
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
}
