using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Trading;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.Core.Storage;

public enum UnsoldHandling
{
    PutBackOnSale,
    Ignored,
}

public sealed record HistoryRecord(long Id, ListedSale Sale, string? Character, UnsoldHandling? Handling);

public sealed class GameHistoryStore
{
    private const string Columns = "id, listed_at, date, item_id, item_name, icon_url, quantity, price, state, character, handling";

    private readonly AtelierDatabase database;

    public GameHistoryStore(AtelierDatabase database)
    {
        this.database = database;
        database.Execute(
            """
            CREATE TABLE IF NOT EXISTS game_history (
                id INTEGER PRIMARY KEY,
                listed_at TEXT NOT NULL,
                date TEXT NOT NULL,
                item_id INTEGER,
                item_name TEXT NOT NULL,
                icon_url TEXT,
                quantity INTEGER NOT NULL CHECK (quantity > 0),
                price INTEGER NOT NULL CHECK (price > 0),
                state TEXT NOT NULL CHECK (state IN ('sold', 'unsold')),
                character TEXT,
                handling TEXT
            ) STRICT;
            CREATE INDEX IF NOT EXISTS game_history_listed_at ON game_history (listed_at);
            """);
        ToPutBack = ReadToPutBack();
    }

    public event Action? Changed;

    public IReadOnlyList<HistoryRecord> ToPutBack { get; private set; }

    public IReadOnlyList<HistoryRecord> Between(string first, string last) =>
        database.Query($"SELECT {Columns} FROM game_history WHERE listed_at BETWEEN $first AND $last ORDER BY listed_at, id", Read, ("$first", first), ("$last", last));

    public void Record(IReadOnlyList<ListedSale> seen, string first, string last, string? character)
    {
        var match = GameHistoryMatch.Between(seen, character, Between(first, last));
        if (match.Added.Count + match.Completed.Count == 0) return;
        database.InTransaction(() =>
        {
            foreach (var sale in match.Added) Insert(sale, character);
            foreach (var record in match.Completed) Complete(record);
        });
        Reload();
    }

    public void Handle(IReadOnlyList<HistoryRecord> records, UnsoldHandling? handling)
    {
        database.InTransaction(() =>
        {
            foreach (var record in records) database.Execute("UPDATE game_history SET handling = $handling WHERE id = $id", ("$handling", handling?.ToString()), ("$id", record.Id));
        });
        Reload();
    }

    private void Reload()
    {
        var latest = ReadToPutBack();
        if (latest.SequenceEqual(ToPutBack)) return;
        ToPutBack = latest;
        Changed?.Invoke();
    }

    private List<HistoryRecord> ReadToPutBack() => database.Query($"SELECT {Columns} FROM game_history WHERE state = 'unsold' AND handling IS NULL ORDER BY listed_at DESC, id", Read);

    private void Insert(ListedSale sale, string? character) => database.Execute(
        "INSERT INTO game_history (listed_at, date, item_id, item_name, icon_url, quantity, price, state, character) VALUES ($listedAt, $date, $itemId, $itemName, $iconUrl, $quantity, $price, $state, $character)",
        ("$listedAt", sale.ListedAt), ("$date", sale.Date), ("$itemId", sale.ItemId), ("$itemName", sale.ItemName), ("$iconUrl", sale.IconUrl), ("$quantity", sale.Quantity), ("$price", sale.Price), ("$state", NameOf(sale.State)), ("$character", character));

    private void Complete(HistoryRecord record) => database.Execute(
        "UPDATE game_history SET item_id = $itemId, item_name = $itemName, icon_url = $iconUrl, character = $character WHERE id = $id",
        ("$itemId", record.Sale.ItemId), ("$itemName", record.Sale.ItemName), ("$iconUrl", record.Sale.IconUrl), ("$character", record.Character), ("$id", record.Id));

    private static string NameOf(SaleState state) => state == SaleState.Sold ? "sold" : "unsold";

    private static HistoryRecord Read(SqliteDataReader row) => new(
        row.GetInt64(0),
        new(row.GetString(1), row.GetString(2), row.IsDBNull(3) ? null : row.GetInt64(3), row.GetString(4), row.IsDBNull(5) ? null : row.GetString(5), row.GetInt64(6), row.GetInt64(7), row.GetString(8) == "sold" ? SaleState.Sold : SaleState.Unsold),
        row.IsDBNull(9) ? null : row.GetString(9),
        row.IsDBNull(10) ? null : Enum.TryParse<UnsoldHandling>(row.GetString(10), out var handling) ? handling : UnsoldHandling.Ignored);
}
