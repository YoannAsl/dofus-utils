using AtelierDofus.Core.Storage;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.Tests;

public sealed class PriceStoreTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private int changes;

    public PriceStoreTests()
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
    public void Tells_once_about_a_price_that_changed()
    {
        prices.Set(289, 1234);
        prices.Set(289, 1234);

        Assert.Equal(1, changes);
    }

    [Fact]
    public void A_price_seen_earlier_does_not_replace_a_newer_one()
    {
        prices.Set(289, 1234);

        Assert.False(prices.SetAsSeen(289, 900, Noon.AddMinutes(-5)));
        Assert.Equal((1234, Noon, 1), (prices.Get(289), prices.DateOf(289), changes));
    }

    [Fact]
    public async Task Waits_for_another_program_to_finish_writing()
    {
        using var other = new SqliteConnection($"Data Source={data.Directory.DatabaseFile};Pooling=False");
        other.Open();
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

        Assert.Equal(1234, new PriceStore(database).Get(289));
    }

    [Fact]
    public void An_undated_price_from_the_site_can_be_read()
    {
        database.Execute("INSERT INTO prices VALUES (289, 1234, '1970-01-01T00:00:00.0000000+00:00')");
        var restarted = new PriceStore(database);

        Assert.Equal((1234, DateTimeOffset.UnixEpoch), (restarted.Get(289), restarted.DateOf(289)));
        Assert.True(restarted.SetAsSeen(289, 900, Noon.AddYears(-1)));
        Assert.Equal(900, restarted.Get(289));
    }

    [Fact]
    public void Keeps_the_rollback_journal_so_a_backup_can_be_copied_over_the_database()
    {
        Assert.Equal("delete", database.Query("PRAGMA journal_mode", row => row.GetString(0)).Single());
    }
}
