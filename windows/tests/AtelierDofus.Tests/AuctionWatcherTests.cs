using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class AuctionWatcherTests : IDisposable
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(400);
    private static readonly OcrDocument Wheat = Repository.OcrFixture("sample");
    private static readonly OcrDocument RuneFo = Repository.OcrFixture("rune_fo");
    private static readonly PlacedText Chat = new(Repository.OcrFixture("birth"), 20, 500);

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private readonly PriceCapture capture;
    private readonly FakeDofusDb dofusDb = new((289, "ble", "Blé"));
    private readonly GameScene scene = new();
    private readonly ManualClock clock = new(new(2026, 12, 21, 20, 0, 0, TimeSpan.Zero));
    private readonly AuctionWatcher watcher;

    public AuctionWatcherTests()
    {
        database = data.Open();
        prices = new(database);
        capture = new(prices, new(database), new(dofusDb.Client(), new(dofusDb.Client(), data.Directory.CatalogueFile)), new(database, new PngFiles()));
        watcher = new(scene, clock);
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public async Task Saves_the_price_shortly_after_a_popup_opens()
    {
        await WatchAsync(scene.Frame(), ticks: 5);
        var outcomes = await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 3);

        var saved = Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes)).Price;
        Assert.Equal(("Blé", 6L, null), (saved.Item.Name, saved.Price, saved.Previous));
        Assert.Equal(6, prices.Get(289));
    }

    [Fact]
    public async Task Finds_a_popup_already_open_when_watching_starts()
    {
        Assert.IsType<CaptureOutcome.Saved>(Assert.Single(await WatchAsync(scene.Frame(Popup(Wheat), Chat), ticks: 4)));
    }

    [Fact]
    public async Task An_unchanged_popup_counts_once_and_is_not_read_again()
    {
        await WatchAsync(scene.Frame(), ticks: 3);
        var popup = scene.Frame(Popup(Wheat));
        await WatchAsync(popup, ticks: 5);
        var reads = scene.Reads.Count;

        Assert.Empty(await WatchAsync(popup, ticks: 50));
        Assert.Equal(reads, scene.Reads.Count);
    }

    [Fact]
    public async Task Nothing_is_read_while_the_screen_stays_still()
    {
        var frame = scene.Frame(Chat);
        await WatchAsync(frame, ticks: 5);
        var reads = scene.Reads.Count;
        await WatchAsync(frame, ticks: 50);

        Assert.Equal(reads, scene.Reads.Count);
    }

    [Fact]
    public async Task Saves_again_when_the_prices_change()
    {
        await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5);
        var outcomes = await WatchAsync(scene.Frame(Popup(With(Wheat, "190", "990"))), ticks: 5);

        var saved = Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes)).Price;
        Assert.Equal((7, 6L), (saved.Price, saved.Previous));
    }

    [Fact]
    public async Task Saves_the_next_item_opened_in_the_same_popup()
    {
        await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5);
        var outcomes = await WatchAsync(scene.Frame(Popup(RuneFo)), ticks: 5);

        Assert.Equal("Rune Fo", Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes)).Price.Item.Name);
        Assert.Equal(27, prices.Get(1519));
    }

    [Fact]
    public async Task Notices_the_popup_closing_then_opening_elsewhere()
    {
        await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5);
        await WatchAsync(scene.Frame(), ticks: 4);
        Assert.Null(watcher.PopupRegion);

        var outcomes = await WatchAsync(scene.Frame(new PlacedText(RuneFo, 60, 40)), ticks: 5);
        Assert.Equal("Rune Fo", Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes)).Price.Item.Name);
    }

    [Fact]
    public async Task Never_saves_a_popup_that_is_still_loading()
    {
        var firstLotOnly = new OcrDocument([.. Wheat.Lines.Where(line => line.Box.Y < 280 || line.Box.X < 60)]);
        await WatchAsync(scene.Frame(), ticks: 3);
        var outcomes = await WatchAsync(scene.Frame(Popup(firstLotOnly)), ticks: 2);
        outcomes.AddRange(await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5));

        Assert.Equal(6, Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes)).Price.Price);
    }

    [Fact]
    public async Task Ignores_a_reading_seen_only_once()
    {
        await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5);
        var outcomes = await WatchAsync(scene.Frame(Popup(With(Wheat, "190", "110"))), ticks: 1);
        outcomes.AddRange(await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5));

        Assert.Empty(outcomes);
        Assert.Equal(6, prices.Get(289));
    }

    [Fact]
    public async Task Keeps_an_unclear_popup_for_review_without_saving()
    {
        var withoutQuantities = new OcrDocument([.. Wheat.Lines.Where(line => line.Box.X > 110 || line.Box.Y < 280)]);
        var outcomes = await WatchAsync(scene.Frame(Popup(withoutQuantities)), ticks: 12);

        var review = Assert.IsType<CaptureOutcome.ToReview>(Assert.Single(outcomes)).Review;
        Assert.Equal(CaptureProblem.LotsToCheck, review.Problem);
        Assert.Equal([review], capture.Reviews);
        Assert.Empty(prices.All);
    }

    [Fact]
    public async Task Keeps_an_unknown_item_for_review()
    {
        var outcomes = await WatchAsync(scene.Frame(Popup(With(Wheat, "Blé", "Xyzzy"))), ticks: 12);

        Assert.Equal(CaptureProblem.ItemUnknown, Assert.IsType<CaptureOutcome.ToReview>(Assert.Single(outcomes)).Review.Problem);
        Assert.Empty(prices.All);
    }

    [Fact]
    public async Task Keeps_the_reading_for_review_when_the_catalogue_is_offline()
    {
        dofusDb.IsOffline = true;
        var outcomes = await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 12);

        Assert.Equal(CaptureProblem.CatalogUnavailable, Assert.IsType<CaptureOutcome.ToReview>(Assert.Single(outcomes)).Review.Problem);
    }

    [Fact]
    public async Task Undoing_restores_the_previous_price_and_is_not_overridden()
    {
        prices.Set(289, 5);
        var popup = scene.Frame(Popup(Wheat));
        var saved = Assert.IsType<CaptureOutcome.Saved>(Assert.Single(await WatchAsync(popup, ticks: 5))).Price;
        capture.Undo(saved);
        await WatchAsync(scene.Frame(), ticks: 4);

        Assert.DoesNotContain(await WatchAsync(popup, ticks: 6), outcome => outcome is CaptureOutcome.Saved);
        Assert.Equal(5, prices.Get(289));
    }

    [Fact]
    public async Task The_overlay_appearing_does_not_start_a_reading()
    {
        var overlay = new PixelRect(600, 24, 360, 70);
        var quiet = scene.Frame();
        await WatchAsync(quiet, ticks: 5);
        var reads = scene.Reads.Count;
        var covered = scene.Frame();
        GameScene.Fill(covered, overlay, 0xFFFFFFFF);
        await WatchAsync(covered, ticks: 10, overlay);
        await WatchAsync(quiet, ticks: 10, overlay);

        Assert.Equal(reads, scene.Reads.Count);
    }

    public static TheoryData<int, int, int, int> OverlaysOnThePopup => new()
    {
        { 600, 560, 160, 90 },
        { 700, 460, 360, 70 },
        { 600, 200, 360, 130 },
        { 1040, 500, 360, 70 },
        { 700, 460, 360, 240 },
    };

    [Theory]
    [MemberData(nameof(OverlaysOnThePopup))]
    public async Task A_popup_opening_under_the_overlay_is_read_once_it_has_gone(int x, int y, int width, int height)
    {
        var overlay = new PixelRect(x, y, width, height);
        await WatchAsync(scene.Frame(), ticks: 5);
        var covered = Covered(overlay, Popup(Wheat));
        Assert.Empty(await WatchAsync(covered, ticks: 10, overlay));
        Assert.Null(watcher.PopupRegion);
        var reads = scene.Reads.Count;
        Assert.Empty(await WatchAsync(covered, ticks: 60, overlay));
        Assert.Equal(reads, scene.Reads.Count);

        var saved = Assert.IsType<CaptureOutcome.Saved>(Assert.Single(await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5))).Price;
        Assert.Equal(("Blé", 6L), (saved.Item.Name, saved.Price));
        Assert.Empty(capture.Reviews);
    }

    [Fact]
    public async Task A_covered_popup_is_not_forgotten_when_something_else_appears()
    {
        var overlay = new PixelRect(400, 240, 360, 90);
        var popup = new PlacedText(Wheat.ToSource(0.75, 0, 0), 400, 290);
        await WatchAsync(scene.Frame(), ticks: 5);
        await WatchAsync(Covered(overlay, popup), ticks: 6, overlay);
        var (covered, uncovered) = (Covered(overlay, popup), scene.Frame(popup));
        foreach (var frame in new[] { covered, uncovered }) GameScene.Fill(frame, new(1350, 850, 250, 150), 0xFFC08040);
        Assert.Empty(await WatchAsync(covered, ticks: 12, overlay));

        Assert.Single(await WatchAsync(uncovered, ticks: 6));
    }

    [Theory]
    [MemberData(nameof(OverlaysOnThePopup))]
    public async Task A_popup_waits_while_the_overlay_covers_it(int x, int y, int width, int height)
    {
        var overlay = new PixelRect(x, y, width, height);
        await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5);
        var region = watcher.PopupRegion;
        var reads = scene.Reads.Count;
        for (var tick = 0; tick < 20; tick++) Assert.Null(await ObserveAsync(Covered(overlay, Popup(With(Wheat, "190", "990"))), overlay));
        Assert.Equal((region, reads), (watcher.PopupRegion, scene.Reads.Count));

        var saved = Assert.IsType<CaptureOutcome.Saved>(Assert.Single(await WatchAsync(scene.Frame(Popup(With(Wheat, "190", "990"))), ticks: 5))).Price;
        Assert.Equal((7, 6L), (saved.Price, saved.Previous));
    }

    [Fact]
    public async Task A_popup_closed_under_the_overlay_is_noticed_once_it_has_gone()
    {
        var overlay = new PixelRect(700, 460, 360, 70);
        await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5);
        await WatchAsync(Covered(overlay), ticks: 10, overlay);
        Assert.NotNull(watcher.PopupRegion);

        await WatchAsync(scene.Frame(), ticks: 4);
        Assert.Null(watcher.PopupRegion);
    }

    [Fact]
    public async Task A_popup_beside_the_overlay_is_read_as_fast_as_without_it()
    {
        var overlay = new PixelRect(600, 24, 360, 70);
        await WatchAsync(Covered(overlay), ticks: 5, overlay);

        Assert.IsType<CaptureOutcome.Saved>(Assert.Single(await WatchAsync(Covered(overlay, Popup(Wheat)), ticks: 3, overlay)));
    }

    [Fact]
    public async Task A_popup_opening_elsewhere_is_read_while_the_overlay_covers_the_last_one()
    {
        var overlay = new PixelRect(700, 460, 360, 70);
        await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5);
        var outcomes = await WatchAsync(Covered(overlay, new PlacedText(RuneFo, 60, 40)), ticks: 5, overlay);

        Assert.Equal("Rune Fo", Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes)).Price.Item.Name);
    }

    [Fact]
    public async Task Small_movements_in_a_covered_popup_start_no_reading()
    {
        var overlay = new PixelRect(700, 460, 360, 70);
        await WatchAsync(scene.Frame(), ticks: 5);
        await WatchAsync(Covered(overlay, Popup(Wheat)), ticks: 5, overlay);
        var reads = scene.Reads.Count;
        for (var tick = 0; tick < 12; tick++)
        {
            var frame = Covered(overlay, Popup(Wheat));
            GameScene.Fill(frame, new(900, 560, 16, 16), tick % 4 < 2 ? 0xFFC08040 : 0xFF4080C0);
            await WatchAsync(frame, ticks: 1, overlay);
        }

        Assert.Equal(reads, scene.Reads.Count);
    }

    [Theory]
    [InlineData(600, 100)]
    [InlineData(20, 20)]
    [InlineData(1200, 600)]
    public void The_overlay_never_covers_the_popup(int x, int y)
    {
        var popup = new PixelRect(x, y, 380, 375);
        var game = new PixelRect(0, 0, 1600, 1000);
        var place = OverlayPlacement.Choose(game, 360, 80, popup);

        Assert.False(place.Intersects(popup));
        Assert.Equal(place, place.Intersect(game));
    }

    [Fact]
    public async Task Finds_a_popup_opening_with_a_new_screen_despite_buying_offers_in_the_chat()
    {
        scene.HidesSmallHeaders = true;
        await WatchAsync(scene.Frame(new PlacedText(RuneFo, 60, 40)), ticks: 5);
        await WatchAsync(NewScreen(), ticks: 5);
        var outcomes = await WatchAsync(NewScreen(Popup(Wheat), BuyingOffers), ticks: 5);

        Assert.Equal("Blé", Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes)).Price.Item.Name);
    }

    [Fact]
    public async Task Finds_a_popup_already_open_when_switching_to_another_game_window()
    {
        scene.HidesSmallHeaders = true;

        Assert.IsType<CaptureOutcome.Saved>(Assert.Single(await WatchAsync(scene.Frame(Popup(Wheat), BuyingOffers), ticks: 5)));
    }

    [Fact]
    public async Task Finds_a_popup_while_everything_moves_around_it()
    {
        for (var tick = 0; tick < 10; tick++) await WatchAsync(WithMovement(scene.Frame(), tick), ticks: 1);
        var outcomes = new List<CaptureOutcome>();
        for (var tick = 0; tick < 8; tick++) outcomes.AddRange(await WatchAsync(WithMovement(scene.Frame(Popup(Wheat)), tick, spared: PopupArea), ticks: 1));

        Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes));
    }

    [Fact]
    public async Task Finds_a_popup_that_never_stops_moving_within_twelve_seconds()
    {
        for (var tick = 0; tick < 10; tick++) await WatchAsync(WithMovement(scene.Frame(), tick), ticks: 1);
        var outcomes = new List<CaptureOutcome>();
        for (var tick = 0; tick < 30; tick++) outcomes.AddRange(await WatchAsync(WithMovement(scene.Frame(Popup(Wheat)), tick), ticks: 1));

        Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes));
    }

    [Fact]
    public async Task Continuous_movement_without_a_popup_is_read_only_now_and_then()
    {
        for (var tick = 0; tick < 100; tick++) await WatchAsync(WithMovement(scene.Frame(), tick), ticks: 1);

        const int checksInFortySeconds = 4, partsOfTheScreen = 4;
        Assert.InRange(scene.Reads.Count, 1, (checksInFortySeconds + 1) * partsOfTheScreen);
    }

    [Fact]
    public async Task Finds_a_popup_whose_buttons_arrive_late()
    {
        var withoutButtons = new OcrDocument([.. Wheat.Lines.Where(line => line.Text != "ACHETER")]);
        await WatchAsync(scene.Frame(), ticks: 3);
        await WatchAsync(scene.Frame(Popup(withoutButtons)), ticks: 6);
        Assert.Empty(prices.All);

        var outcomes = await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 6);
        Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes));
    }

    [Fact]
    public async Task Finds_a_second_popup_opened_beside_the_first()
    {
        await WatchAsync(scene.Frame(Popup(Wheat)), ticks: 5);
        var both = scene.Frame(Popup(Wheat), new PlacedText(RuneFo, 60, 40));
        var outcomes = await WatchAsync(both, ticks: 32);

        Assert.Equal("Rune Fo", Assert.IsType<CaptureOutcome.Saved>(Assert.Single(outcomes)).Price.Item.Name);
        Assert.Empty(await WatchAsync(both, ticks: 60));
    }

    private static readonly PixelRect PopupArea = new(660, 260, 460, 460);

    private static PlacedText BuyingOffers => new(new([.. Enumerable.Range(0, 6).Select(line =>
        new OcrLine("Achète rune pa", [new("Achète", new(0, line * 24, 46, 12)), new("rune", new(52, line * 24, 30, 12)), new("pa", new(88, line * 24, 16, 12))]))]), 30, 780);

    private PixelImage Covered(PixelRect overlay, params PlacedText[] texts)
    {
        var frame = scene.Frame(texts);
        GameScene.Fill(frame, overlay, 0xFFFFFFFF);
        bool IsVisible(OcrWord word) => word.Box.Right <= overlay.X || word.Box.X >= overlay.Right || word.Box.Bottom <= overlay.Y || word.Box.Y >= overlay.Bottom;
        var visible = texts.SelectMany(text => text.OnScreen.Lines).Select(line => new OcrLine(line.Text, [.. line.Words.Where(IsVisible)])).Where(line => line.Words.Count > 0);
        scene.Alias(frame, scene.Frame(new PlacedText(new([.. visible]))));
        return frame;
    }

    private Task<WatchEvent?> ObserveAsync(PixelImage frame, PixelRect? overlay)
    {
        clock.Advance(Tick);
        return watcher.ObserveAsync(frame, overlay);
    }

    private PixelImage NewScreen(params PlacedText[] texts)
    {
        var frame = scene.Frame(texts);
        for (var y = 0; y < frame.Height; y += 32) GameScene.Fill(frame, new(texts.Length * 8, y, frame.Width, 4), texts.Length == 0 ? 0xFF204060 : 0xFF604020);
        return frame;
    }

    private static PixelImage WithMovement(PixelImage frame, int tick, PixelRect? spared = null)
    {
        for (var y = 4; y < frame.Height; y += 32)
        {
            for (var x = 4; x < frame.Width; x += 32)
            {
                var sprite = new PixelRect(x, y, 16, 16);
                if (spared?.Intersects(sprite) != true) GameScene.Fill(frame, sprite, tick % 2 == 0 ? 0xFFC08040 : 0xFF4080C0);
            }
        }
        return frame;
    }

    private static PlacedText Popup(OcrDocument document) => new(document, 700, 300);

    private static OcrDocument With(OcrDocument document, string word, string replacement) =>
        new([.. document.Lines.Select(line => line.Words.Any(entry => entry.Text == word)
            ? new OcrLine(line.Text.Replace(word, replacement), [.. line.Words.Select(entry => entry.Text == word ? entry with { Text = replacement } : entry)])
            : line)]);

    private async Task<List<CaptureOutcome>> WatchAsync(PixelImage frame, int ticks, PixelRect? overlay = null)
    {
        var outcomes = new List<CaptureOutcome>();
        for (var tick = 0; tick < ticks; tick++)
        {
            switch (await ObserveAsync(frame, overlay))
            {
                case WatchEvent.PopupRead read:
                    if (await capture.HandleAsync(read.Reading, read.Preview, CaptureTrigger.Automatic) is var outcome and not CaptureOutcome.AlreadyHandled) outcomes.Add(outcome);
                    break;
                case WatchEvent.PopupClosed:
                    capture.ForgetOpenPopup();
                    break;
            }
        }
        return outcomes;
    }
}
