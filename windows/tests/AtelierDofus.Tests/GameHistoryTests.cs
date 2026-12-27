using System.IO;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Tests;

public sealed class GameHistoryTests : IDisposable
{
    private static readonly Account Alba = new(1, "Alba");
    private static readonly Account Brune = new(2, "Brune");
    private static readonly IndexedItem[] Items =
    [
        .. new[] { "Clef du Repaire de Skeunk", "Volkorne Indigo", "Aluminite", "Clef du Clos des Blops", "Potion d'Amour", "Âme capturée : Gelaviv le Glaçon", "Âme capturée : Geloliaine l'Aérien", "Âme capturée : Crustensyl le Pragmatique", "Sceau Souverain du Roissingue", "Les Maidartes", "Amulette Séculaire" }
            .Select((name, index) => new IndexedItem(index + 1, name, 100, 50 + index, true, true)),
    ];
    private static readonly WrittenSale Key = new("12/16/2026 • 05:42", "Clef du Repaire de Skeunk", "6 939");
    private static readonly WrittenSale Unsold = new("12/14/2026 • 20:34", "Aluminite", "3 954", "100", SaleState.Unsold);
    private static readonly WrittenSale Soul = new("12/13/2026 • 10:32", "Âme capturée : Gelaviv le Glaçon", "61 905", "1", SaleState.Unsold);
    private static readonly WrittenSale OtherSoul = Soul with { Name = "Âme capturée : Geloliaine l'Aérien", Price = "63 549" };

    private readonly TemporaryData data = new();
    private readonly SteadyClock clock = new();
    private readonly GameScene scene = new();
    private AtelierDatabase database;
    private TradeLog log;
    private GameSaleStore sales;
    private GameHistoryStore history;
    private SalesCapture capture;
    private AuctionWatcher watcher;

    public GameHistoryTests() => Start(Items);

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Theory]
    [InlineData("sales_history_mixed.png", new[]
    {
        "2026-12-16T05:42 Clef du Repaire de Skeunk 1 6939 Sold", "2026-12-16T05:42 Clef du Repaire de Skeunk 1 6939 Sold", "2026-12-15T23:06 Volkorne Indigo 1 16995 Sold", "2026-12-15T19:25 Clef du Repaire de Skeunk 1 6939 Sold",
        "2026-12-14T20:34 Aluminite 100 3954 Unsold", "2026-12-14T20:34 Aluminite 100 3954 Unsold", "2026-12-14T10:47 Clef du Clos des Blops 100 38625 Sold", "2026-12-14T06:12 Clef du Repaire de Skeunk 1 6939 Sold", "2026-12-14T06:12 Clef du Repaire de Skeunk 1 6939 Sold",
        "2026-12-14T03:21 Potion d'Amour 10 849365 Sold", "2026-12-13T16:50 Clef du Repaire de Skeunk 1 6939 Sold", "2026-12-13T16:50 Clef du Repaire de Skeunk 1 6939 Sold",
    })]
    [InlineData("sales_history_unsold.png", new[]
    {
        "2026-12-14T20:34 Aluminite 100 3954 Unsold", "2026-12-14T20:34 Aluminite 100 3954 Unsold",
        "2026-12-13T10:32 Âme capturée : Gelaviv le Glaçon 1 61905 Unsold", "2026-12-13T10:32 Âme capturée : Gelaviv le Glaçon 1 61905 Unsold", "2026-12-13T10:32 Âme capturée : Gelaviv le Glaçon 1 61905 Unsold", "2026-12-13T10:32 Âme capturée : Gelaviv le Glaçon 1 61905 Unsold",
        "2026-12-13T10:32 Âme capturée : Geloliaine l'Aérien 1 63549 Unsold", "2026-12-13T10:32 Âme capturée : Geloliaine l'Aérien 1 63549 Unsold",
        "2026-12-13T10:32 Âme capturée : Crustensyl le Pragmatique 1 96579 Unsold", "2026-12-13T10:32 Âme capturée : Crustensyl le Pragmatique 1 96579 Unsold", "2026-12-13T10:32 Âme capturée : Crustensyl le Pragmatique 1 96579 Unsold", "2026-12-13T10:32 Âme capturée : Crustensyl le Pragmatique 1 96579 Unsold",
    })]
    public async Task Reads_every_row_of_the_real_windows(string file, string[] rows)
    {
        await ShowPictureAsync(file);
        Assert.Equal(rows.Order(StringComparer.Ordinal), Rows());

        await ShowPictureAsync(file);
        Assert.Equal(rows.Length, Rows().Count);
    }

    [Fact]
    public async Task Tells_sold_from_unsold_at_the_usual_windows_scale()
    {
        await ShowPictureAsync("sales_history_1x_mixed.png");

        Assert.Equal(8_331_315, Records().Where(record => record.Sale.State == SaleState.Sold).Sum(record => record.Sale.Price));
        string[] unsold = ["2026-12-20T14:05 Sceau Souverain du Roissingue 1 1616006 Unsold", "2026-12-20T20:16 Les Maidartes 1 610300 Unsold", "2026-12-20T20:16 Les Maidartes 1 661336 Unsold", "2026-12-20T22:06 Sceau Souverain du Roissingue 1 1616006 Unsold"];
        var read = Rows().Where(row => row.EndsWith("Unsold", StringComparison.Ordinal)).ToList();
        Assert.Equal(unsold, read.Distinct());
        Assert.InRange(read.Count, 4, 5);
    }

    [Fact]
    public async Task Only_crafted_sales_reach_the_balance()
    {
        log.Save(new Trade("craft", "2026-12-01T10:00:00.000Z", TradeKind.Craft, 1, Key.Name, null, 100, 5, 100, 0, []));
        await ShowAsync(new(Key, Key with { State = SaleState.Unsold }, Unsold, Unsold with { State = SaleState.Sold }));

        Assert.Equal(6_939, Assert.Single(log.Trades, trade => trade.Kind == TradeKind.Sale).Amount);
        Assert.Single(sales.All);
        Assert.Equal((4, 2), (Records().Count, history.ToPutBack.Count));
        Assert.All(Records(), record => Assert.Equal("Alba", record.Character));
    }

    [Fact]
    public async Task A_row_whose_badge_is_unclear_waits_for_a_clear_reading()
    {
        await ShowAsync(new(Key, Unsold with { State = null }) { Sold = "1", Unsold = "1", Total = "6 939" });
        Assert.Equal(["2026-12-16T05:42 Clef du Repaire de Skeunk 1 6939 Sold"], Rows());

        await ShowAsync(new(Key, Unsold));
        Assert.Equal(["2026-12-14T20:34 Aluminite 100 3954 Unsold", "2026-12-16T05:42 Clef du Repaire de Skeunk 1 6939 Sold"], Rows());
    }

    [Fact]
    public async Task Nothing_is_saved_when_the_rows_contradict_the_counters_of_the_game()
    {
        await ShowAsync(new(Key, Unsold with { State = SaleState.Sold }) { Sold = "1", Unsold = "1", Total = "10 893" });
        await ShowAsync(new(Unsold, Soul) { Unsold = "1" });
        Assert.Empty(Records());
    }

    [Fact]
    public async Task Scrolling_back_and_forth_and_restarting_count_each_row_once()
    {
        WrittenSale[] list =
        [
            Key, Key, Unsold, Unsold,
            .. Enumerable.Repeat(Soul, 8), .. Enumerable.Repeat(OtherSoul, 3), .. Enumerable.Repeat(Soul, 6), .. Enumerable.Repeat(OtherSoul, 4), .. Enumerable.Repeat(Soul, 5),
            Key with { When = "12/22/2026 • 10:00" }, Unsold with { When = "12/22/2026 • 09:00" },
        ];
        async Task CheckAsync()
        {
            foreach (var first in new[] { 0, 3, 6, 9, 12, 15, 18, 20, 16, 11, 5, 0 }) await WatchAsync(Frame(new(list) { ScrolledBy = first * SalesWindow.RowHeight }), 6);
            Assert.Equal((list.Length, 19, 7), (Records().Count, Records().Count(record => record.Sale.Price == 61_905), Records().Count(record => record.Sale.Price == 63_549)));
        }

        await CheckAsync();
        await WatchAsync(scene.Frame(), 8);
        await CheckAsync();
        Restart(Items);
        await CheckAsync();
    }

    [Fact]
    public async Task Sorting_and_filtering_add_nothing()
    {
        WrittenSale[] list = [Key, Unsold, Unsold, Soul, OtherSoul, OtherSoul, Soul, Soul];
        await WatchAsync(Frame(new(list)), 6);
        await WatchAsync(Frame(new([.. list.OrderBy(sale => sale.Price)])), 6);
        await WatchAsync(Frame(new([.. list.OrderBy(sale => sale.Name)])), 6);
        await WatchAsync(Frame(new([.. list.Reverse()])), 6);
        await WatchAsync(Frame(new([.. list.Skip(1)]) { Filter = "Invendus" }), 6);

        Assert.Equal(list.Length, Records().Count);
    }

    [Fact]
    public async Task The_same_history_on_two_characters_is_recorded_once()
    {
        await ShowAsync(new(Unsold, Unsold, Soul), Alba);
        await ShowAsync(new(Unsold, Unsold, Soul), Brune);
        await WatchAsync(Frame(new(Unsold, Unsold, Soul, Soul)), 8, Brune);
        await ShowAsync(new(Unsold, Soul), new(3, null));

        Assert.Equal(["Alba", "Alba", "Alba", "Brune"], Records().OrderBy(record => record.Id).Select(record => record.Character));
        Assert.Equal((2, 2), (Records().Count(record => record.Sale.ItemName == Unsold.Name), Records().Count(record => record.Sale.ItemName == Soul.Name)));
    }

    [Theory]
    [InlineData(UnsoldHandling.PutBackOnSale)]
    [InlineData(UnsoldHandling.Ignored)]
    public async Task An_item_handled_on_one_character_does_not_come_back_through_another(UnsoldHandling handling)
    {
        await ShowAsync(new(Unsold, Unsold, Soul), Alba);
        history.Handle(history.ToPutBack, handling);
        await ShowAsync(new(Unsold, Unsold, Soul), Brune);

        Assert.Empty(history.ToPutBack);
        Assert.Equal(3, Records().Count);
    }

    [Fact]
    public async Task Two_histories_opened_in_turn_are_both_kept_and_never_joined()
    {
        WrittenSale[] shared = [Key, Unsold, Soul, OtherSoul];
        var alba = new SalesWindow([Key with { When = "12/16/2026 • 07:20" }, .. shared]);
        var brune = new SalesWindow([.. shared, Soul with { When = "12/13/2026 • 09:15" }]);
        await WatchAsync(scene.Frame(), 8);
        for (var turn = 0; turn < 2; turn++)
        {
            await WatchAsync(Frame(alba), 8, Alba);
            await WatchAsync(Frame(brune), 8, Brune);
        }

        Assert.Equal(["Alba", "Alba", "Alba", "Alba", "Alba", "Brune"], Records().OrderBy(record => record.Id).Select(record => record.Character));
        Assert.Equal(["2026-12-13T09:15", "2026-12-16T07:20"], Records().Select(record => record.Sale.ListedAt).Where(listedAt => listedAt is "2026-12-13T09:15" or "2026-12-16T07:20"));
    }

    [Fact]
    public async Task Scrolling_the_same_long_history_on_two_characters_adds_nothing()
    {
        WrittenSale[] list = [Key, Unsold, .. Enumerable.Repeat(Soul, 9), .. Enumerable.Repeat(OtherSoul, 5), Key with { When = "12/12/2026 • 10:00" }, Unsold with { When = "12/12/2026 • 09:00" }];
        await WatchAsync(scene.Frame(), 8);
        foreach (var account in new[] { Alba, Brune, Alba })
        {
            foreach (var first in new[] { 0, 3, 6, 3, 0 }) await WatchAsync(Frame(new(list) { ScrolledBy = first * SalesWindow.RowHeight }), 6, account);
        }

        Assert.Equal((list.Length, 9, 5), (Records().Count, Records().Count(record => record.Sale.Price == 61_905), Records().Count(record => record.Sale.Price == 63_549)));
        Assert.All(Records(), record => Assert.Equal("Alba", record.Character));
    }

    [Fact]
    public async Task A_crafted_sale_read_on_two_characters_counts_once_in_the_balance()
    {
        log.Save(new Trade("craft", "2026-12-01T10:00:00.000Z", TradeKind.Craft, 1, Key.Name, null, 100, 5, 100, 0, []));
        await ShowAsync(new(Key, Key, Unsold), Alba);
        await ShowAsync(new(Key, Key, Unsold), Brune);

        Assert.Equal(2, log.Trades.Count(trade => trade.Kind == TradeKind.Sale));
        Assert.Equal(2, sales.All.Count);
        Assert.Equal(3, Records().Count);
    }

    [Fact]
    public async Task A_row_seen_before_the_name_was_known_is_completed()
    {
        await ShowAsync(new(Unsold, Soul), new(1, null));
        Assert.All(Records(), record => Assert.Null(record.Character));

        await ShowAsync(new(Unsold, Soul), Alba);
        Assert.Equal(["Alba", "Alba"], Records().Select(record => record.Character));
    }

    [Fact]
    public async Task Cut_and_unknown_names_are_kept_once_and_completed_later()
    {
        Restart([Items[0]]);
        var cut = Soul with { Name = "Âme capturée : Crustensyl le Pragmati.„" };
        await ShowAsync(new(cut, Unsold with { Name = "Muldo Pourpre" }));
        Assert.Equal([(null, "Muldo Pourpre"), (null, "Âme capturée : Crustensyl le Pragmati…")], Records().Select(record => (record.Sale.ItemId, record.Sale.ItemName)).OrderBy(item => item.ItemName, StringComparer.Ordinal));

        await ShowAsync(new(cut, Unsold with { Name = "Muldo Pourpro" }));
        Assert.Equal(2, Records().Count);

        Restart(Items);
        await ShowAsync(new(cut, Unsold with { Name = "Muldo Pourpre" }));
        Assert.Equal([(null, "Muldo Pourpre"), (8L, "Âme capturée : Crustensyl le Pragmatique")], Records().Select(record => (record.Sale.ItemId, record.Sale.ItemName)).OrderBy(item => item.ItemName, StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_known_row_read_with_a_look_alike_digit_is_not_another_one()
    {
        await ShowAsync(new(Unsold));
        await ShowAsync(new(Unsold with { When = "12/14/2026 • 20:31" }));
        Assert.Equal("2026-12-14T20:34", Assert.Single(Records()).Sale.ListedAt);
    }

    [Fact]
    public async Task A_handled_item_stays_away_until_it_is_unsold_again()
    {
        await ShowAsync(new(Unsold, Soul));
        history.Handle(history.ToPutBack, UnsoldHandling.PutBackOnSale);
        await ShowAsync(new(Unsold, Soul));
        Restart(Items);
        await ShowAsync(new(Unsold, Soul));
        Assert.Empty(history.ToPutBack);

        await ShowAsync(new(Unsold with { When = "12/26/2026 • 09:30" }, Unsold, Soul));
        Assert.Equal("2026-12-26T09:30", Assert.Single(history.ToPutBack).Sale.ListedAt);
    }

    [Fact]
    public async Task Backups_hold_the_history_and_the_export_leaves_it_out()
    {
        await ShowAsync(new(Unsold, Soul));
        var backup = database.BackUp("essai");
        database.Execute("DELETE FROM game_history");
        database.Dispose();
        File.Copy(backup, data.Directory.DatabaseFile, overwrite: true);
        Start(Items);
        Assert.Equal(2, Records().Count);

        var transfer = new BackupTransfer(database, new(database, clock), log, clock);
        Assert.DoesNotContain("Aluminite", transfer.ExportForWebApp(transfer.Snapshot()));
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(database), nameof(log), nameof(sales), nameof(history), nameof(capture), nameof(watcher))]
    private void Start(IndexedItem[] items)
    {
        Directory.CreateDirectory(data.Directory.Path);
        File.WriteAllText(data.Directory.CatalogueFile, System.Text.Json.JsonSerializer.Serialize(new { Format = 1, Stamp = new CatalogueStamp("1", items.Length), Items = items }));
        database = data.Open(clock);
        log = new(database, new(database, clock));
        sales = new(database, log);
        history = new(database);
        var catalogue = new ItemCatalogue(new FakeDofusDb().Client(), data.Directory.CatalogueFile);
        catalogue.LoadFromDisk();
        capture = new(sales, log, catalogue, new(database), history, clock);
        watcher = new(scene, clock);
    }

    private void Restart(IndexedItem[] items)
    {
        database.Dispose();
        Start(items);
    }

    private IReadOnlyList<HistoryRecord> Records() => history.Between("0", "9");

    private List<string> Rows() => [.. Records().Select(record => $"{record.Sale.ListedAt} {record.Sale.ItemName} {record.Sale.Quantity} {record.Sale.Price} {record.Sale.State}").Order(StringComparer.Ordinal)];

    private PixelImage Frame(SalesWindow window) => scene.Frame(window.At(300, 150));

    private async Task ShowAsync(SalesWindow window, Account? account = null)
    {
        await WatchAsync(scene.Frame(), 8);
        await WatchAsync(Frame(window), 8, account);
    }

    private async Task ShowPictureAsync(string file)
    {
        const int margin = 10;
        var picture = ImageConversion.FromFile(Path.Combine(Repository.Root, "windows", "tests", "AtelierDofus.Tests", "Fixtures", file));
        var game = new PixelImage(picture.Width + 2 * margin, picture.Height + 2 * margin);
        GameScene.Fill(game, game.Bounds, 0xFF4A5A3A);
        watcher = new(new UpscalingTextReader(new WindowsTextRecognizer()), clock);
        await WatchAsync(game, 3);
        var open = game.Crop(game.Bounds);
        for (var row = 0; row < picture.Height; row++) picture.Bgra.AsSpan(row * picture.Stride, picture.Stride).CopyTo(open.Bgra.AsSpan((margin + row) * open.Stride + margin * PixelImage.BytesPerPixel));
        await WatchAsync(open, 8);
    }

    private async Task WatchAsync(PixelImage frame, int ticks, Account? account = null)
    {
        for (var tick = 0; tick < ticks; tick++)
        {
            clock.Advance();
            var seen = await watcher.ObserveAsync(frame);
            if (seen is WatchEvent.SalesRead read) capture.Handle(read.Reading, account ?? Alba);
            if (seen is WatchEvent.SalesClosed) capture.ForgetOpenWindow();
        }
    }

    private sealed class SteadyClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 12, 26, 18, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance() => now += TimeSpan.FromMilliseconds(700);
    }
}
