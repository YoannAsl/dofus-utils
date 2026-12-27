using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Tests;

public sealed class SalesHistoryTests : IDisposable
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(400);
    private static readonly GameItem Seal = new(1, "Sceau Souverain du Roissingue", 200, HasRecipe: true);
    private static readonly GameItem Shoes = new(2, "Les Maidartes", 199, HasRecipe: true);
    private static readonly GameItem Amulet = new(3, "Amulette Séculaire", 200, HasRecipe: true);
    private static readonly GameItem Gloves = new(4, "Les Maidantes", 190, HasRecipe: true);
    private static readonly WrittenSale ShoesSale = new("12/20/2026 • 20:16", "Les Maidartes", "661 336");
    private static readonly WrittenSale CheaperShoesSale = ShoesSale with { Price = "610 300" };
    private static readonly WrittenSale SealSale = new("12/20/2026 • 22:06", "Sceau Souverain du Roissingue", "1 616 006");
    private static readonly SalesWindow Screenshot = new(
        SealSale, ShoesSale, CheaperShoesSale, ShoesSale,
        SealSale with { When = "12/20/2026 • 14:05" }, new("12/20/2026 • 12:35", "Amulette Séculaire", "3 166 331"));

    private readonly TemporaryData data = new();
    private readonly ParisClock clock = new(new(2026, 12, 22, 16, 30, 0, TimeSpan.Zero));
    private readonly GameScene scene = new();
    private AtelierDatabase database;
    private TradeLog log;
    private GameSaleStore sales;
    private GameHistoryStore history;
    private SalesCapture capture;
    private AuctionWatcher watcher;
    private Account? account = new(1, "Alba");

    public SalesHistoryTests()
    {
        Directory.CreateDirectory(data.Directory.Path);
        File.WriteAllText(data.Directory.CatalogueFile, System.Text.Json.JsonSerializer.Serialize(new
        {
            Format = 1,
            Stamp = new CatalogueStamp("1", 4),
            Items = new[] { Seal, Shoes, Amulet, Gloves }.Select(item => new IndexedItem(item.Id, item.Name, item.Level, null, true, true)),
        }));
        Start();
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.28)]
    [InlineData(1.92)]
    public async Task Adds_the_six_sales_of_the_real_window_once(double scale)
    {
        CraftEverything();
        NoteByHand(Shoes, 610_300, "2026-12-20T17:42:00.000Z");
        var reader = new UpscalingTextReader(new WindowsTextRecognizer());
        watcher = new(reader, clock);
        var game = new PixelImage((int)(2000 * scale), (int)(1070 * scale));
        GameScene.Fill(game, game.Bounds, 0xFF4A5A3A);
        var open = game.Crop(game.Bounds);
        Paste(Scaled(ImageConversion.FromFile(Path.Combine(Repository.Root, "windows", "tests", "AtelierDofus.Tests", "Fixtures", "sales_history.png")), scale), open, (int)(548 * scale), (int)(250 * scale));

        await WatchAsync(game, 3);
        var added = Assert.IsType<SalesOutcome.Handled>(Assert.Single(await WatchAsync(open, 6))).Match.Added;
        Assert.Equal(8_331_315, added.Sum(sale => sale.Row.Amount));
        Assert.Equal(["2026-12-20T11:35:00.000Z", "2026-12-20T13:05:00.000Z", "2026-12-20T19:16:00.000Z", "2026-12-20T19:16:00.000Z", "2026-12-20T19:16:00.000Z", "2026-12-20T21:06:00.000Z"], added.Select(sale => sale.Date).Order());
        Assert.Equal(6 + 1, GameSales().Count);
        Assert.Equal([32_321, 32_321, 63_327], GameSales().Where(sale => sale.Amount > 1_000_000).Select(sale => sale.Fees).Order());

        await WatchAsync(game, 6);
        Assert.Empty(await WatchAsync(open, 6));
        Assert.Equal(6 + 1, GameSales().Count);
    }

    [Fact]
    public async Task Reopening_scrolling_sorting_and_restarting_add_nothing_again()
    {
        CraftEverything();
        await ShowAsync(Screenshot);
        Assert.Equal(6, GameSales().Count);

        Assert.Empty(await ShowAsync(Screenshot));
        Assert.Empty(await ShowAsync(new SalesWindow([.. Screenshot.Sales.OrderBy(sale => sale.Price)])));
        Assert.Empty(await ShowAsync(new SalesWindow(ShoesSale, ShoesSale)));
        Restart();
        Assert.Empty(await ShowAsync(Screenshot));
        Assert.Equal(6, GameSales().Count);
    }

    [Fact]
    public async Task Counts_identical_rows()
    {
        Craft(Shoes, 5);
        await ShowAsync(new SalesWindow(ShoesSale));
        var second = Assert.Single(await ShowAsync(new SalesWindow(ShoesSale, ShoesSale)));

        Assert.Single(Assert.IsType<SalesOutcome.Handled>(second).Match.Added);
        Assert.Equal(2, GameSales().Count);
    }

    [Fact]
    public async Task Reads_a_long_list_as_it_scrolls()
    {
        Craft(Shoes, 40);
        var list = Enumerable.Range(0, 30).Select(row => ShoesSale with { When = $"12/2{row / 10}/2026 • 0{row % 10}:05" }).ToArray();
        await WatchAsync(scene.Frame(), 3);
        for (var scrolled = 0.0; scrolled <= 19 * SalesWindow.RowHeight + 1; scrolled += 95) await WatchAsync(Frame(new SalesWindow(list) { ScrolledBy = scrolled }), 6);
        await WatchAsync(Frame(new SalesWindow(list) { ScrolledBy = 19 * SalesWindow.RowHeight }), 6);
        Assert.Equal(list.Select(sale => sale.When).Order(), GameSales().Select(sale => $"{DateTimeOffset.Parse(sale.Date).AddHours(1):MM'/'dd'/'yyyy • HH:mm}").Order());

        for (var scrolled = 19 * SalesWindow.RowHeight; scrolled > 0; scrolled -= 61) Assert.Empty(await WatchAsync(Frame(new SalesWindow(list) { ScrolledBy = scrolled }), 6));
        Assert.Equal(30, GameSales().Select(sale => sale.Date).Distinct().Count());
    }

    [Fact]
    public async Task Undone_and_deleted_sales_do_not_come_back()
    {
        CraftEverything();
        var match = Assert.IsType<SalesOutcome.Handled>(Assert.Single(await ShowAsync(new SalesWindow(ShoesSale, SealSale)))).Match;
        sales.TakeBack(match.Added);
        Assert.Empty(GameSales());
        Assert.Empty(await ShowAsync(new SalesWindow(ShoesSale, SealSale)));

        await ShowAsync(Screenshot);
        Assert.Equal(4, GameSales().Count);
        foreach (var sale in GameSales()) log.DeleteTrade(sale.Id);
        Restart();
        Assert.Empty(await ShowAsync(Screenshot));
        Assert.Empty(GameSales());
    }

    [Theory]
    [InlineData("2026-12-20T17:42:00.000Z", 2)]
    [InlineData("2026-12-20T19:15:59.000Z", 2)]
    [InlineData("2026-12-20T19:16:00.000Z", 1)]
    [InlineData("2026-12-20T19:45:00.000Z", 1)]
    public async Task Only_a_sale_typed_after_the_game_sold_it_is_the_same_sale(string typedAt, int expected)
    {
        Craft(Shoes, 3);
        NoteByHand(Shoes, 610_300, typedAt);
        await ShowAsync(new SalesWindow(CheaperShoesSale));

        Assert.Equal(expected, GameSales().Count);
        Assert.Equal(expected == 1 ? GameSaleState.AlreadyNoted : GameSaleState.Added, Assert.Single(sales.All).State);
    }

    [Fact]
    public async Task A_typed_sale_stands_for_one_row_only_and_the_row_can_still_be_added()
    {
        Craft(Shoes, 5);
        clock.Advance(TimeSpan.FromDays(3));
        NoteByHand(Shoes, 661_336, "2026-12-24T09:00:00.000Z");
        var match = Assert.IsType<SalesOutcome.Handled>(Assert.Single(await ShowAsync(new SalesWindow(ShoesSale, ShoesSale)))).Match;
        Assert.Equal((1, 1), (match.Added.Count, match.AlreadyNoted.Count));

        var added = sales.AddAsAnotherSale(match.AlreadyNoted[0]);
        Assert.Equal(3, GameSales().Count);
        sales.TakeBack([added], [match.AlreadyNoted[0]]);
        Assert.Equal((2, 1), (GameSales().Count, sales.All.Count(sale => sale.State == GameSaleState.AlreadyNoted)));
        Assert.Empty(await ShowAsync(new SalesWindow(ShoesSale, ShoesSale)));
    }

    [Fact]
    public async Task Leaves_the_balance_alone_for_items_never_crafted_even_with_a_similar_name()
    {
        Craft(Gloves, 5);
        Assert.Empty(await ShowAsync(Screenshot));
        Assert.Empty(GameSales());
        Assert.Empty(sales.All);
        Assert.Equal(6, Recorded().Count);
    }

    [Fact]
    public async Task Never_adds_unsold_items()
    {
        CraftEverything();
        Assert.Empty(await ShowAsync(new SalesWindow([.. Screenshot.Sales.Select(AsUnsold)]) { Filter = "Invendus" }));
        Assert.Empty(sales.All);

        await ShowAsync(new SalesWindow([AsUnsold(Screenshot.Sales[0]), .. Screenshot.Sales[1..]]));
        Assert.Equal(5, GameSales().Count);
        Assert.Equal(5, sales.All.Count);
    }

    [Fact]
    public async Task Sales_beyond_the_crafted_stock_wait_for_the_user()
    {
        Craft(Shoes, 2);
        var match = Assert.IsType<SalesOutcome.Handled>(Assert.Single(await ShowAsync(Screenshot))).Match;
        Assert.Equal((2, 1), (match.Added.Count, match.Waiting.Count));
        Assert.Empty(await ShowAsync(Screenshot));

        sales.TakeBack(match.Added);
        Assert.Empty(await ShowAsync(Screenshot));
        Assert.Empty(GameSales());

        NoteByHand(Shoes, match.Waiting[0].Row.Amount, "2026-12-20T20:35:00.000Z");
        Assert.Single(Assert.IsType<SalesOutcome.Handled>(Assert.Single(await ShowAsync(Screenshot))).Match.AlreadyNoted);
        Assert.Equal((1, 0), (GameSales().Count, sales.All.Count(sale => sale.State == GameSaleState.Waiting)));
    }

    [Fact]
    public async Task A_sale_older_than_the_craft_waits_for_the_user()
    {
        log.Save(new Trade("late", "2026-12-20T19:45:00.000Z", TradeKind.Craft, Shoes.Id, Shoes.Name, null, 199, 1, 100, 0, []));
        await ShowAsync(new SalesWindow(ShoesSale));

        Assert.Empty(GameSales());
        Assert.Equal(GameSaleState.Waiting, Assert.Single(sales.All).State);
    }

    [Fact]
    public async Task A_price_that_breaks_the_total_is_not_saved_until_it_is_read_well()
    {
        CraftEverything();
        var misread = new SalesWindow([SealSale with { Price = "616 006" }, .. Screenshot.Sales[1..]]) { Total = "8 331 315" };
        Assert.Equal(new SalesOutcome.NotSaved(SalesProblem.ReadingUncertain), Assert.Single(await ShowAsync(misread)));
        Assert.Empty(GameSales());

        await ShowAsync(Screenshot);
        Assert.Equal(6, GameSales().Count);
    }

    [Theory]
    [InlineData("12/20/2026 • 20:l6", "1")]
    [InlineData("12/20/2026 • 20:16", "")]
    public async Task An_unreadable_row_is_left_out_and_said_once(string when, string quantity)
    {
        CraftEverything();
        var window = new SalesWindow(SealSale, ShoesSale with { When = when, Quantity = quantity });
        var outcome = Assert.IsType<SalesOutcome.Handled>(Assert.Single(await ShowAsync(window)));

        Assert.Equal((1, 1), (outcome.Match.Added.Count, outcome.Unread));
        Assert.Equal(Seal.Id, Assert.Single(GameSales()).ItemId);
        await ShowAsync(new SalesWindow(SealSale, ShoesSale));
        Assert.Equal(2, GameSales().Count);
    }

    [Theory]
    [InlineData("661 33")]
    [InlineData("6B1 336")]
    [InlineData("")]
    public async Task One_unreadable_price_holds_a_whole_list_back(string price)
    {
        CraftEverything();
        var window = new SalesWindow(SealSale, ShoesSale with { Price = price }) { Total = "2 277 342" };
        Assert.Equal(new SalesOutcome.NotSaved(SalesProblem.ReadingUncertain), Assert.Single(await ShowAsync(window)));
        Assert.Empty(GameSales());

        await ShowAsync(new SalesWindow(SealSale, ShoesSale));
        Assert.Equal(2, GameSales().Count);
    }

    [Fact]
    public void Readings_that_disagree_keep_only_what_they_share()
    {
        SalesHistoryReading Read(params WrittenSale[] rows) => SalesHistoryParser.Parse((new SalesWindow(rows) { Total = "2 277 342" }).Document, new(880, 605))!;
        var good = Read(SealSale, ShoesSale);
        bool[] Readable(params SalesHistoryReading[] readings) => [.. SalesHistoryReading.Combined([SalesHistoryReading.Agreed(readings)]).Lines.Select(line => line.IsReadable)];

        Assert.Equal([true, true], Readable(good, good, Read(SealSale)));
        Assert.Equal([true, false], Readable(good, Read(SealSale), Read(SealSale)));
        Assert.Equal([true, false], Readable(good, good, Read(SealSale, ShoesSale with { When = "12/20/2026 • 20:18" })));
        Assert.Null(SalesHistoryReading.Agreed([good, good, Read(SealSale) with { Total = 1 }]).Total);
    }

    [Fact]
    public void The_total_settles_a_price_read_two_ways_only_when_one_answer_fits()
    {
        SalesHistoryReading Read(string total, params string[] prices) =>
            SalesHistoryParser.Parse(new SalesWindow([.. prices.Select(price => ShoesSale with { Price = price })]) { Total = total }.Document, new(880, 605))!;
        long?[] Amounts(params SalesHistoryReading[] readings) => [.. SalesHistoryReading.Combined([SalesHistoryReading.Agreed(readings)]).Lines.Select(line => line.Amount)];

        Assert.Equal([1_616_006, 610_300], Amounts(Read("2 226 306", "616 006", "610 300"), Read("2 226 306", "1 616 006", "610 300"), Read("2 226 306", "616 006", "610 300")));
        Assert.Equal([null, null], Amounts(Read("1 326 672", "661 336", "665 336"), Read("1 326 672", "665 336", "661 336")));
        Assert.Equal([null, null], Amounts(Read("2 226 306", "616 006", "610 300"), Read("2 226 306", "616 006", "610 300")));
    }

    [Fact]
    public async Task A_known_row_read_with_a_look_alike_digit_is_not_a_new_sale()
    {
        Craft(Shoes, 5);
        await ShowAsync(new SalesWindow(ShoesSale));
        await ShowAsync(new SalesWindow(ShoesSale with { When = "12/20/2026 • 20:18" }));
        Assert.Single(GameSales());

        await ShowAsync(new SalesWindow(ShoesSale with { When = "12/20/2026 • 20:18" }, ShoesSale));
        Assert.Equal(2, GameSales().Count);
    }

    [Theory]
    [InlineData("03/02/2026", "2026-03-04", null)]
    [InlineData("03/02/2026", "2026-03-04", DateOrder.DayFirst)]
    public async Task Reads_dates_that_could_be_either_way(string date, string today, DateOrder? remembered)
    {
        clock.Set(DateTimeOffset.Parse($"{today}T12:00:00Z"));
        if (remembered is { } order) new SettingsStore(database).Write("ventes-du-jeu-ordre-des-dates", order.ToString());
        log.Save(new Trade("craft", "2026-01-01T10:00:00.000Z", TradeKind.Craft, Shoes.Id, Shoes.Name, null, 199, 5, 100, 0, []));
        await ShowAsync(new SalesWindow(ShoesSale with { When = $"{date} • 20:16" }));

        Assert.Equal(remembered is null ? "2026-03-02T19:16:00.000Z" : "2026-02-03T19:16:00.000Z", Assert.Single(GameSales()).Date);
    }

    [Fact]
    public async Task Does_not_guess_dates_that_nothing_settles()
    {
        clock.Set(DateTimeOffset.Parse("2026-12-22T12:00:00Z"));
        log.Save(new Trade("craft", "2026-01-01T10:00:00.000Z", TradeKind.Craft, Shoes.Id, Shoes.Name, null, 199, 5, 100, 0, []));
        Assert.Equal(new SalesOutcome.NotSaved(SalesProblem.DatesAmbiguous), Assert.Single(await ShowAsync(new SalesWindow(ShoesSale with { When = "03/02/2026 • 20:16" }))));

        await ShowAsync(new SalesWindow(ShoesSale with { When = "11/28/2026 • 20:16" }));
        await ShowAsync(new SalesWindow(ShoesSale with { When = "03/02/2026 • 20:16" }));
        Assert.Equal(["2026-03-02T19:16:00.000Z", "2026-11-28T19:16:00.000Z"], GameSales().Select(sale => sale.Date).Order());
    }

    [Fact]
    public async Task Says_when_the_item_list_is_missing()
    {
        File.Delete(data.Directory.CatalogueFile);
        Restart();
        CraftEverything();
        Assert.Equal(new SalesOutcome.NotSaved(SalesProblem.CatalogueMissing), Assert.Single(await ShowAsync(Screenshot)));
    }

    [Fact]
    public async Task An_open_window_that_does_not_change_is_not_read_again()
    {
        CraftEverything();
        var frame = Frame(Screenshot);
        await WatchAsync(frame, 6);
        var reads = scene.Reads.Count;
        var hovered = frame.Crop(frame.Bounds);
        scene.Alias(hovered, frame);
        for (var y = 0; y < hovered.Height; y++)
        {
            for (var x = 0; x < hovered.Width; x++)
            {
                var offset = y * hovered.Stride + x * PixelImage.BytesPerPixel;
                if (hovered.Bgra[offset] < 90) hovered.Bgra[offset] += 25;
            }
        }
        await WatchAsync(hovered, 10);
        await WatchAsync(frame, 10);

        Assert.Equal(reads, scene.Reads.Count);
    }

    [Fact]
    public async Task Prices_are_still_captured_before_during_and_after()
    {
        CraftEverything();
        var wheat = new PlacedText(Repository.OcrFixture("sample"), 1080, 40);
        var prices = 0;
        async Task CountAsync(PixelImage frame)
        {
            for (var tick = 0; tick < 35; tick++)
            {
                clock.Advance(Tick);
                var seen = await watcher.ObserveAsync(frame);
                if (seen is WatchEvent.PopupRead) prices++;
                if (seen is WatchEvent.SalesRead read) capture.Handle(read.Reading);
            }
        }

        await CountAsync(scene.Frame(wheat));
        Assert.Equal(1, prices);
        await CountAsync(Frame(Screenshot));
        Assert.Equal((1, 6), (prices, GameSales().Count));
        Assert.Null(watcher.PopupRegion);
        await CountAsync(scene.Frame(Screenshot.At(20, 300), wheat));
        Assert.Equal(2, prices);
        await CountAsync(scene.Frame());
        Assert.Null(watcher.SalesRegion);
        await CountAsync(scene.Frame(wheat));
        Assert.Equal(3, prices);
    }

    [Fact]
    public async Task A_failed_batch_leaves_nothing_behind()
    {
        CraftEverything();
        database.Execute("CREATE TRIGGER refuse BEFORE INSERT ON settings WHEN new.name LIKE 'vente-du-jeu:%|3|%' BEGIN SELECT RAISE(ABORT, 'full'); END");
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => ShowAsync(Screenshot));
        Restart();
        Assert.Empty(GameSales());

        database.Execute("DROP TRIGGER refuse");
        await ShowAsync(Screenshot);
        Assert.Equal(6, GameSales().Count);
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(database), nameof(log), nameof(sales), nameof(history), nameof(capture), nameof(watcher))]
    private void Start()
    {
        database = data.Open(clock);
        log = new(database, new(database, clock));
        sales = new(database, log);
        history = new(database);
        var catalogue = new ItemCatalogue(new FakeDofusDb().Client(), data.Directory.CatalogueFile);
        catalogue.LoadFromDisk();
        capture = new(sales, log, catalogue, new(database), history, clock);
        watcher = new(scene, clock);
    }

    private void Restart()
    {
        database.Dispose();
        Start();
    }

    private List<Trade> GameSales() => [.. log.Trades.Where(trade => trade.Kind == TradeKind.Sale)];

    private void CraftEverything()
    {
        foreach (var item in new[] { Seal, Shoes, Amulet }) Craft(item, 5);
    }

    private void Craft(GameItem item, long quantity) =>
        log.Save(new Trade(Guid.NewGuid().ToString(), "2026-12-01T10:00:00.000Z", TradeKind.Craft, item.Id, item.Name, null, item.Level, quantity, 100 * quantity, 0, []));

    private void NoteByHand(GameItem item, long amount, string date) =>
        log.Save(new Trade(Guid.NewGuid().ToString(), date, TradeKind.Sale, item.Id, item.Name, null, item.Level, 1, amount, 0, []));

    private static WrittenSale AsUnsold(WrittenSale sale) => sale with { State = SaleState.Unsold };

    private IReadOnlyList<HistoryRecord> Recorded() => history.Between("0", "9");

    private PixelImage Frame(SalesWindow window) => scene.Frame(window.At(300, 150));

    private async Task<List<SalesOutcome>> ShowAsync(SalesWindow window)
    {
        await WatchAsync(scene.Frame(), 8);
        return await WatchAsync(Frame(window), 8);
    }

    private async Task<List<SalesOutcome>> WatchAsync(PixelImage frame, int ticks)
    {
        var outcomes = new List<SalesOutcome>();
        for (var tick = 0; tick < ticks; tick++)
        {
            clock.Advance(Tick);
            switch (await watcher.ObserveAsync(frame))
            {
                case WatchEvent.SalesRead read:
                    if (capture.Handle(read.Reading, account) is var outcome and not SalesOutcome.NothingNew) outcomes.Add(outcome);
                    break;
                case WatchEvent.SalesClosed:
                    capture.ForgetOpenWindow();
                    break;
            }
        }
        return outcomes;
    }

    private static PixelImage Scaled(PixelImage image, double scale) =>
        scale == 1 ? image : ImageConversion.FromBitmap(new TransformedBitmap(ImageConversion.ToBitmap(image), new ScaleTransform(scale, scale)));

    private static void Paste(PixelImage image, PixelImage target, int x, int y)
    {
        for (var row = 0; row < image.Height; row++) image.Bgra.AsSpan(row * image.Stride, image.Stride).CopyTo(target.Bgra.AsSpan((y + row) * target.Stride + x * PixelImage.BytesPerPixel));
    }

    private sealed class ParisClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset now = now;

        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");

        public override DateTimeOffset GetUtcNow() => now;

        public void Set(DateTimeOffset date) => now = date;

        public void Advance(TimeSpan elapsed) => now += elapsed;
    }
}
