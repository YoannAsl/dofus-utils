using System.Text.Json;
using System.Text.Json.Serialization;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Core.Storage;

[JsonConverter(typeof(JsonStringEnumConverter<GameSaleState>))]
public enum GameSaleState
{
    Added,
    AlreadyNoted,
    Waiting,
    Ignored,
}

public sealed record GameSaleRow(string SoldAt, long ItemId, long Quantity, long Amount);

public sealed record GameSale(GameSaleRow Row, int Copy, string Date, SessionItem Item, GameSaleState State, string? TradeId)
{
    public Trade ToTrade(string id) => new(id, Date, TradeKind.Sale, Item.Id, Item.Name, Item.IconId, Item.Level, Row.Quantity, Row.Amount, ItemLedger.TaxOn(Row.Amount), []);
}

public sealed class GameSaleStore(AtelierDatabase database, TradeLog log) : SharedTables<IReadOnlyList<GameSale>>(database)
{
    private const string Prefix = "vente-du-jeu:";

    public IReadOnlyList<GameSale> All => Content;

    public GameSaleMatch Handle(IReadOnlyList<SeenSale> seen, bool showsWholeList)
    {
        var match = GameSaleMatch.Nothing;
        Write(() =>
        {
            match = GameSaleMatch.Between(seen, showsWholeList, Read(), TradeLog.ReadFrom(Database));
            foreach (var trade in match.Trades) TradeLog.Upsert(Database, trade);
            foreach (var sale in match.Sales) Upsert(sale);
        });
        log.Reload();
        return match;
    }

    public GameSale AddAsAnotherSale(GameSale sale)
    {
        var added = sale with { State = GameSaleState.Added, TradeId = Guid.NewGuid().ToString() };
        Write(() =>
        {
            TradeLog.Upsert(Database, sale.ToTrade(added.TradeId));
            Upsert(added);
        });
        log.Reload();
        return added;
    }

    public void Ignore(IReadOnlyList<GameSale> sales) => Restore([.. sales.Select(sale => sale with { State = GameSaleState.Ignored })]);

    public void Restore(IReadOnlyList<GameSale> sales) => Write(() =>
    {
        foreach (var sale in sales) Upsert(sale);
    });

    public void TakeBack(IReadOnlyList<GameSale> added, IReadOnlyList<GameSale>? before = null)
    {
        Write(() =>
        {
            foreach (var sale in added)
            {
                Database.Execute("DELETE FROM trades WHERE id = $id", ("$id", sale.TradeId));
                Upsert(sale with { State = GameSaleState.Ignored, TradeId = null });
            }
            foreach (var sale in before ?? []) Upsert(sale);
        });
        log.Reload();
    }

    public void PutBack(GameSaleMatch match)
    {
        Write(() =>
        {
            foreach (var trade in match.Trades) TradeLog.Upsert(Database, trade);
            foreach (var sale in match.Added) Upsert(sale);
        });
        log.Reload();
    }

    protected override IReadOnlyList<GameSale> Read() =>
        [.. Database.Query("SELECT value FROM settings WHERE substr(name, 1, $length) = $prefix ORDER BY name", row => JsonSerializer.Deserialize<GameSale>(row.GetString(0))!, ("$length", Prefix.Length), ("$prefix", Prefix))];

    private void Upsert(GameSale sale) =>
        Database.Execute("INSERT INTO settings (name, value) VALUES ($name, $value) ON CONFLICT (name) DO UPDATE SET value = excluded.value", ("$name", NameOf(sale)), ("$value", JsonSerializer.Serialize(sale)));

    private static string NameOf(GameSale sale) => $"{Prefix}{sale.Row.SoldAt}|{sale.Row.ItemId}|{sale.Row.Quantity}|{sale.Row.Amount}|{sale.Copy}";
}
