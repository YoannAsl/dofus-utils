using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Storage;

public sealed record ImportedPrices(int Added, int AlreadySaved);

public sealed class BackupTransfer(AtelierDatabase database, PriceStore prices, TradeLog log, TimeProvider? clock = null)
{
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public ImportedPrices Import(WebBackup backup)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var date = backup.ExportedAt is { } exportedAt && exportedAt <= now ? exportedAt : now;
        var added = 0;
        database.BackUp("avant-import");
        database.InTransaction(() =>
        {
            foreach (var (id, price) in backup.Prices) added += prices.AddIfMissing(id, price, date) ? 1 : 0;
            foreach (var (id, coefficient) in backup.ShatterCoefficients) TradeLog.UpsertCoefficient(database, id, coefficient);
            foreach (var shatter in backup.Shatters) TradeLog.Upsert(database, shatter);
            foreach (var trade in backup.Trades) TradeLog.Upsert(database, trade);
        });
        prices.ReloadAfterImport();
        log.Reload();
        return new(added, backup.Prices.Count - added);
    }

    public WebBackup Snapshot()
    {
        prices.PickUpExternalChanges();
        var content = TradeLog.ReadFrom(database);
        return new(new Dictionary<long, long>(prices.All), content.Shatters, content.Coefficients, content.Trades);
    }

    public string ExportForWebApp()
    {
        var backup = Snapshot();
        var root = new JsonObject
        {
            ["exportedAt"] = SiteDate.Now(clock ?? TimeProvider.System),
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
            ["kind"] = TradeLog.KindName(trade.Kind),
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
}
