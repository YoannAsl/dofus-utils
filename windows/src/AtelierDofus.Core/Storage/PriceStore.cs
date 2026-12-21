using System.Globalization;

namespace AtelierDofus.Core.Storage;

public sealed class PriceStore
{
    private readonly AtelierDatabase database;
    private readonly TimeProvider clock;
    private Dictionary<long, long> prices = [];

    public PriceStore(AtelierDatabase database, TimeProvider? clock = null)
    {
        this.database = database;
        this.clock = clock ?? TimeProvider.System;
        Reload();
    }

    public event Action? Changed;

    public IReadOnlyDictionary<long, long> All => prices;

    public long? Get(long itemId) => prices.TryGetValue(itemId, out var price) ? price : null;

    public void Set(long itemId, long? price)
    {
        if (Get(itemId) == price) return;
        if (price is { } value)
        {
            Upsert(itemId, value);
            prices[itemId] = value;
        }
        else
        {
            database.Execute("DELETE FROM prices WHERE item_id = $id", ("$id", itemId));
            prices.Remove(itemId);
        }
        Changed?.Invoke();
    }

    public void Clear()
    {
        database.BackUp("avant-effacement");
        database.Execute("DELETE FROM prices");
        Reload();
        Changed?.Invoke();
    }

    internal void Upsert(long itemId, long price) =>
        database.Execute(
            "INSERT INTO prices (item_id, price, updated_at) VALUES ($id, $price, $now) ON CONFLICT (item_id) DO UPDATE SET price = excluded.price, updated_at = excluded.updated_at",
            ("$id", itemId), ("$price", price), ("$now", clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)));

    internal void ReloadAfterImport()
    {
        Reload();
        Changed?.Invoke();
    }

    private void Reload() => prices = database.Query("SELECT item_id, price FROM prices", row => (Id: row.GetInt64(0), Price: row.GetInt64(1))).ToDictionary(row => row.Id, row => row.Price);
}
