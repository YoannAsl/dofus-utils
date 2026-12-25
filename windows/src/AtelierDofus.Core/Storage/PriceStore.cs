using System.Globalization;

namespace AtelierDofus.Core.Storage;

public sealed class PriceStore : ISharedStore
{
    private readonly AtelierDatabase database;
    private readonly TimeProvider clock;
    private Dictionary<long, long> prices = [];
    private Dictionary<long, DateTimeOffset> dates = [];
    private long externalChanges;

    public PriceStore(AtelierDatabase database, TimeProvider? clock = null)
    {
        this.database = database;
        this.clock = clock ?? TimeProvider.System;
        Reload();
    }

    public event Action? Changed;

    public IReadOnlyDictionary<long, long> All => prices;

    public long? Get(long itemId) => prices.TryGetValue(itemId, out var price) ? price : null;

    public DateTimeOffset? DateOf(long itemId) => dates.TryGetValue(itemId, out var date) ? date : null;

    public void Set(long itemId, long? price)
    {
        ChangeFromLatest(() =>
        {
            if (Get(itemId) == price) return false;
            if (price is { } value) Write(itemId, value, clock.GetUtcNow());
            else Remove(itemId);
            return true;
        });
    }

    public bool SetAsSeen(long itemId, long price, DateTimeOffset seenAt)
    {
        return ChangeFromLatest(() =>
        {
            if (DateOf(itemId) > seenAt) return false;
            Write(itemId, price, seenAt);
            return true;
        });
    }

    public void PickUpExternalChanges()
    {
        if (ReloadIfChangedElsewhere()) Changed?.Invoke();
    }

    public void Restore(long itemId, (long Price, DateTimeOffset Date)? previous)
    {
        if (previous is var (price, date)) Write(itemId, price, date);
        else Remove(itemId);
        Changed?.Invoke();
    }

    public void Clear()
    {
        database.BackUp("avant-effacement");
        database.Execute("DELETE FROM prices");
        Reload();
        Changed?.Invoke();
    }

    internal bool AddIfMissing(long itemId, long price, DateTimeOffset date) =>
        database.Execute("INSERT INTO prices (item_id, price, updated_at) VALUES ($id, $price, $date) ON CONFLICT (item_id) DO NOTHING", ("$id", itemId), ("$price", price), ("$date", Stamp(date))) > 0;

    private void Upsert(long itemId, long price, DateTimeOffset date) =>
        database.Execute(
            "INSERT INTO prices (item_id, price, updated_at) VALUES ($id, $price, $now) ON CONFLICT (item_id) DO UPDATE SET price = excluded.price, updated_at = excluded.updated_at",
            ("$id", itemId), ("$price", price), ("$now", Stamp(date)));

    private static string Stamp(DateTimeOffset date) => date.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    internal void ReloadAfterImport()
    {
        Reload();
        Changed?.Invoke();
    }

    private bool ChangeFromLatest(Func<bool> change)
    {
        var isReloaded = false;
        var isChanged = false;
        try
        {
            database.InTransaction(() =>
            {
                isReloaded = ReloadIfChangedElsewhere();
                isChanged = change();
            });
        }
        catch
        {
            Reload();
            throw;
        }
        if (isReloaded || isChanged) Changed?.Invoke();
        return isChanged;
    }

    private bool ReloadIfChangedElsewhere()
    {
        if (database.ExternalChanges() == externalChanges) return false;
        var (oldPrices, oldDates) = (prices, dates);
        Reload();
        return !(SameEntries(oldPrices, prices) && SameEntries(oldDates, dates));
    }

    private static bool SameEntries<T>(Dictionary<long, T> left, Dictionary<long, T> right) where T : IEquatable<T> =>
        left.Count == right.Count && left.All(entry => right.TryGetValue(entry.Key, out var value) && value.Equals(entry.Value));

    private void Write(long itemId, long price, DateTimeOffset date)
    {
        Upsert(itemId, price, date);
        prices[itemId] = price;
        dates[itemId] = date;
    }

    private void Remove(long itemId)
    {
        database.Execute("DELETE FROM prices WHERE item_id = $id", ("$id", itemId));
        prices.Remove(itemId);
        dates.Remove(itemId);
    }

    private void Reload()
    {
        externalChanges = database.ExternalChanges();
        var rows = database.Query("SELECT item_id, price, updated_at FROM prices", row => (Id: row.GetInt64(0), Price: row.GetInt64(1), Date: DateTimeOffset.Parse(row.GetString(2), CultureInfo.InvariantCulture)));
        prices = rows.ToDictionary(row => row.Id, row => row.Price);
        dates = rows.ToDictionary(row => row.Id, row => row.Date);
    }
}
