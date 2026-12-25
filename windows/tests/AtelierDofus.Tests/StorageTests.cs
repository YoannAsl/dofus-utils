using System.IO;
using System.Text.Json.Nodes;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly TemporaryData data = new();

    public void Dispose() => data.Dispose();

    [Fact]
    public void A_known_type_name_survives_an_item_seen_without_it()
    {
        var wheat = new GameItem(289, "Blé", 1, 34, "Céréale");
        using (var database = data.Open())
        {
            var items = new KnownItemStore(database);
            items.Remember([wheat]);
            items.Remember([wheat with { Level = 2, TypeName = null }]);
            Assert.Equal(wheat with { Level = 2 }, items.Find(289));
        }

        using var reopened = data.Open();
        Assert.Equal(wheat with { Level = 2 }, new KnownItemStore(reopened).Find(289));
    }

    [Fact]
    public void An_item_that_changes_type_does_not_keep_the_name_of_the_old_one()
    {
        using var database = data.Open();
        var items = new KnownItemStore(database);
        items.Remember([new(289, "Blé", 1, 34, "Céréale")]);
        items.Remember([new(289, "Blé", 1, 35)]);
        Assert.Null(items.Find(289)!.TypeName);
    }

    [Fact]
    public void Keeps_prices_items_and_settings_between_runs()
    {
        var wheat = new GameItem(289, "Blé", 1, 34, "Céréale", false, "https://api.dofusdb.fr/img/items/34009.png");
        using (var database = data.Open())
        {
            new PriceStore(database).Set(289, 1234);
            new KnownItemStore(database).Remember([wheat]);
            new SettingsStore(database).Write("theme", "Dark");
        }

        using var reopened = data.Open();
        Assert.Equal(1234, new PriceStore(reopened).Get(289));
        Assert.Equal(wheat, new KnownItemStore(reopened).Find(289));
        Assert.Equal("Dark", new SettingsStore(reopened).Read("theme"));
    }

    [Fact]
    public void Clearing_a_price_removes_it()
    {
        using var database = data.Open();
        var prices = new PriceStore(database);
        prices.Set(289, 1234);
        prices.Set(289, null);

        Assert.Null(new PriceStore(database).Get(289));
    }

    [Fact]
    public void Backs_up_once_a_day_and_keeps_the_last_thirty()
    {
        var clock = new ManualClock(new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));
        data.Open(clock).Dispose();
        Assert.Empty(data.Backups);

        for (var day = 0; day < 33; day++)
        {
            data.Open(clock).Dispose();
            data.Open(clock).Dispose();
            clock.Advance(TimeSpan.FromDays(1));
        }

        Assert.Equal(30, data.Backups.Length);
        Assert.Contains("2027-01-02", data.Backups.Order().Last());
    }

    [Fact]
    public void A_backup_holds_the_prices_erased_after_it()
    {
        using (var database = data.Open())
        {
            var prices = new PriceStore(database);
            prices.Set(289, 1234);
            prices.Clear();
            Assert.Empty(prices.All);
        }

        File.Copy(Assert.Single(data.Backups), data.Directory.DatabaseFile, overwrite: true);
        using var restored = data.Open();
        Assert.Equal(1234, new PriceStore(restored).Get(289));
    }

    [Fact]
    public void Refuses_a_database_from_a_newer_version_without_touching_it()
    {
        using (var database = data.Open()) database.Execute("PRAGMA user_version = 99");

        Assert.Throws<UnsupportedDatabaseException>(() => data.Open());
        using var connection = new SqliteConnection($"Data Source={data.Directory.DatabaseFile};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        Assert.Equal(99L, command.ExecuteScalar());
    }

    [Fact]
    public void Upgrades_a_first_version_database_without_losing_anything()
    {
        using (var database = data.Open())
        {
            database.Execute("DROP TABLE capture_reviews");
            database.Execute("DROP TABLE craft_list; DROP TABLE smithmagic_session_runes; DROP TABLE smithmagic_sessions; DROP TABLE stables");
            database.Execute("PRAGMA user_version = 1");
            new PriceStore(database).Set(289, 1234);
        }

        using var upgraded = data.Open();
        Assert.Equal(1234, new PriceStore(upgraded).Get(289));
        Assert.Empty(new ReviewStore(upgraded, new AtelierDofus.App.Platform.PngFiles()).All);
        Assert.Contains("avant-mise-a-niveau", Assert.Single(data.Backups));
    }

    [Fact]
    public void Imports_everything_the_web_app_exports_and_exports_it_back_unchanged()
    {
        var webExport = WebExport();
        using var database = data.Open();
        var prices = new PriceStore(database);
        var transfer = new BackupTransfer(database, prices, new TradeLog(database, prices));

        transfer.Import(WebBackupReader.Read(webExport));

        Assert.Equal((25, 1234, 98000), (prices.Get(1519), prices.Get(289), prices.Get(33401)));
        Assert.Single(data.Backups);
        var expected = JsonNode.Parse(webExport)!.AsObject();
        var actual = JsonNode.Parse(transfer.ExportForWebApp(transfer.Snapshot()))!.AsObject();
        expected.Remove("exportedAt");
        actual.Remove("exportedAt");
        Assert.True(JsonNode.DeepEquals(expected, actual), actual.ToJsonString());
    }

    [Fact]
    public void An_import_only_adds_the_missing_prices_and_dates_them_from_the_export()
    {
        var now = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualClock(now);
        using var database = data.Open(clock);
        var prices = new PriceStore(database, clock);
        prices.Set(289, 1);
        var log = new TradeLog(database, prices);

        var imported = new BackupTransfer(database, prices, log, clock).Import(WebBackupReader.Read(WebExport()));

        var exported = new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
        Assert.Equal(new ImportedPrices(2, 1), imported);
        Assert.Equal((1, now), (prices.Get(289), prices.DateOf(289)));
        Assert.Equal((98000, exported), (prices.Get(33401), prices.DateOf(33401)));
        Assert.Equal((2, 3), (log.Shatters.Count, log.Trades.Count));
        var saved = new PriceStore(database);
        Assert.Equal((1, now, exported), (saved.Get(289), saved.DateOf(289), saved.DateOf(1519)));
    }

    [Fact]
    public void An_import_leaves_alone_a_price_that_only_the_database_knows()
    {
        using var database = data.Open();
        var prices = new PriceStore(database);
        database.Execute("INSERT INTO prices VALUES (289, 1, '1970-01-01T00:00:00.0000000+00:00')");

        var imported = new BackupTransfer(database, prices, new TradeLog(database, prices)).Import(WebBackupReader.Read("""{"itemPrices":{"289":1234}}"""));

        Assert.Equal(new ImportedPrices(0, 1), imported);
        Assert.Equal((1, DateTimeOffset.UnixEpoch), (prices.Get(289), prices.DateOf(289)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"exportedAt\":null,")]
    [InlineData("\"exportedAt\":2026,")]
    [InlineData("\"exportedAt\":{},")]
    [InlineData("\"exportedAt\":\"\",")]
    [InlineData("\"exportedAt\":\"hier\",")]
    [InlineData("\"exportedAt\":\"\\ud800\",")]
    [InlineData("\"exportedAt\":\"0001-01-01T00:00:00+14:00\",")]
    [InlineData("\"exportedAt\":\"2026-12-25T12:00:01.000Z\",")]
    public void Prices_from_an_export_without_a_usable_date_are_dated_now(string exportedAt)
    {
        var clock = new ManualClock(new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));
        using var database = data.Open(clock);
        var prices = new PriceStore(database, clock);

        new BackupTransfer(database, prices, new TradeLog(database, prices), clock).Import(WebBackupReader.Read("{" + exportedAt + "\"prices\":{\"1519\":10}}"));

        Assert.Equal((10, clock.GetUtcNow()), (prices.Get(1519), prices.DateOf(1519)));
    }

    [Fact]
    public void Importing_adds_to_existing_data_and_can_be_repeated()
    {
        using var database = data.Open();
        var prices = new PriceStore(database);
        prices.Set(289, 1);
        prices.Set(44, 700);
        var transfer = new BackupTransfer(database, prices, new TradeLog(database, prices));

        transfer.Import(WebBackupReader.Read(WebExport()));
        transfer.Import(WebBackupReader.Read(WebExport()));

        Assert.Equal((1, 700, 98000), (prices.Get(289), prices.Get(44), prices.Get(33401)));
        var snapshot = transfer.Snapshot();
        Assert.Equal((2, 3), (snapshot.Shatters.Count, snapshot.Trades.Count));
    }

    [Theory]
    [InlineData("pas du json", "Le fichier n’est pas un JSON valide.")]
    [InlineData("[]", "Le fichier n’est pas une sauvegarde d’Atelier Dofus.")]
    [InlineData("""{"name":"autre"}""", "Le fichier n’est pas une sauvegarde d’Atelier Dofus.")]
    [InlineData("""{"prices":{"1519":10},"trades":{}}""", "La section trades est mal formée.")]
    [InlineData("""{"prices":{"1519":-4}}""", "prices « 1519 » : prix invalide.")]
    [InlineData("""{"prices":{"1519":10},"brisages":[{"id":"a","date":2026,"itemName":"X","quantity":1,"unitCost":0,"runes":[]}]}""", "brisages n°1 : date invalide.")]
    [InlineData("""{"brisages":[{"id":"a","date":"2026-01-01","itemName":"X","quantity":1,"unitCost":0,"runes":[{"id":"5","quantity":1}]}]}""", "brisages n°1, rune n°1 : id invalide.")]
    public void Rejects_a_malformed_file_as_a_whole(string json, string problem)
    {
        var error = Assert.Throws<InvalidBackupException>(() => WebBackupReader.Read(json));
        Assert.Contains(problem, error.Problems);
    }

    [Fact]
    public void Reads_the_bare_price_map_of_the_first_version()
    {
        var backup = WebBackupReader.Read("""{"1519":"12 500","1521":7,"1522":""}""");

        Assert.Equal(new Dictionary<long, long> { [1519] = 12500, [1521] = 7 }, backup.Prices);
    }

    private static string WebExport() => Repository.ReadText("windows", "tests", "AtelierDofus.Tests", "Fixtures", "web-export.json");
}
