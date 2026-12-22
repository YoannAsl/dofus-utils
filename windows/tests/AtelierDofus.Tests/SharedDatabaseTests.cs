using AtelierDofus.Core.Storage;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.Tests;

public sealed class SharedDatabaseTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private int changes;

    public SharedDatabaseTests()
    {
        database = data.Open();
        prices = new(database, new ManualClock(Noon));
        prices.Changed += () => changes++;
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void Picks_up_a_price_another_program_wrote()
    {
        WriteElsewhere(289, 1234, Noon);

        prices.PickUpExternalChanges();
        prices.PickUpExternalChanges();

        Assert.Equal((1234, Noon, 1), (prices.Get(289), prices.DateOf(289), changes));
    }

    [Fact]
    public void Its_own_writes_are_not_taken_for_external_ones()
    {
        prices.Set(289, 1234);
        prices.PickUpExternalChanges();

        Assert.Equal(1, changes);
    }

    [Fact]
    public void A_change_that_leaves_prices_alone_goes_unnoticed()
    {
        Elsewhere("INSERT INTO settings (name, value) VALUES ('web-merge:x', 'y')");
        prices.PickUpExternalChanges();

        Assert.Equal(0, changes);
    }

    [Fact]
    public void A_price_seen_earlier_does_not_replace_a_newer_one_written_elsewhere()
    {
        WriteElsewhere(289, 1234, Noon.AddMinutes(5));

        Assert.False(prices.SetAsSeen(289, 900, Noon));
        Assert.Equal(1234, prices.Get(289));
    }

    [Fact]
    public void Typing_the_price_known_before_an_external_change_is_saved()
    {
        prices.Set(289, 900);
        WriteElsewhere(289, 1234, Noon);
        prices.Set(289, 900);

        prices.PickUpExternalChanges();
        Assert.Equal(900, new PriceStore(database).Get(289));
    }

    [Fact]
    public async Task Waits_for_another_program_to_finish_writing()
    {
        using var other = Connect();
        using var transaction = other.BeginTransaction();
        using (var command = other.CreateCommand())
        {
            command.CommandText = "INSERT INTO prices VALUES (1, 2, '2026-12-01T12:00:00.0000000+00:00')";
            command.ExecuteNonQuery();
        }
        var write = Task.Run(() => prices.Set(289, 1234));
        await Task.Delay(300);
        Assert.False(write.IsCompleted);
        transaction.Commit();
        await write;

        Assert.Equal((2, 1234), (prices.Get(1), prices.Get(289)));
    }

    [Fact]
    public void An_undated_price_from_the_site_can_be_read()
    {
        Elsewhere("INSERT INTO prices VALUES (289, 1234, '1970-01-01T00:00:00.0000000+00:00')");

        Assert.True(prices.SetAsSeen(289, 900, Noon.AddYears(-1)));
        Assert.Equal(900, prices.Get(289));
    }

    [Fact]
    public void Keeps_the_rollback_journal_so_a_backup_can_be_copied_over_the_database()
    {
        Assert.Equal("delete", database.Query("PRAGMA journal_mode", row => row.GetString(0)).Single());
    }

    private void WriteElsewhere(long item, long price, DateTimeOffset date) =>
        Elsewhere($"INSERT OR REPLACE INTO prices VALUES ({item}, {price}, '{date.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffff}+00:00')");

    private void Elsewhere(string sql)
    {
        using var connection = Connect();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private SqliteConnection Connect()
    {
        var connection = new SqliteConnection($"Data Source={data.Directory.DatabaseFile};Pooling=False");
        connection.Open();
        return connection;
    }
}
