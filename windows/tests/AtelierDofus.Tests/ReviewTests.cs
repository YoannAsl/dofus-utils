using System.IO;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class ReviewTests : IDisposable
{
    private static readonly GameItem Wheat = new(289, "Blé", 1);

    private readonly TemporaryData data = new();
    private readonly ManualClock clock = new(new(2026, 12, 21, 20, 0, 0, TimeSpan.Zero));
    private readonly FakeDofusDb dofusDb = new((289, "ble", "Blé"));
    private AtelierDatabase database;
    private PriceStore prices = null!;
    private PriceCapture capture = null!;

    public ReviewTests()
    {
        database = data.Open(clock);
        Compose();
    }

    private string[] Images => Directory.Exists(data.Directory.ReviewsFolder) ? Directory.GetFiles(data.Directory.ReviewsFolder) : [];

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public async Task A_failed_reading_survives_a_restart_with_its_image_and_text()
    {
        await FailAsync("Xyzzy", 120);
        Restart();

        var review = Assert.Single(capture.Reviews);
        Assert.Equal(("Xyzzy", 160, "Xyzzy\nNiv. 160"), (review.Reading.ItemName, review.Reading.Level, review.Reading.RawText));
        Assert.Equal([new(1, 120)], review.Reading.Lots);
        Assert.Equal((CaptureProblem.ItemUnknown, clock.GetUtcNow()), (review.Problem, review.SeenAt));
        Assert.Equal(Preview().Bgra, capture.LoadImage(review)!.Bgra);
    }

    [Fact]
    public async Task Repeats_of_one_failure_are_merged()
    {
        await FailAsync("Xyzzy", 120);
        clock.Advance(TimeSpan.FromHours(1));
        await FailAsync("XYZZY", 130);
        Restart();

        var review = Assert.Single(capture.Reviews);
        Assert.Equal((2, 130L, clock.GetUtcNow()), (review.Times, review.Reading.Lots[0].TotalPrice, review.SeenAt));
        Assert.Single(Images);
    }

    [Fact]
    public async Task Only_the_latest_failures_are_kept()
    {
        for (var number = 0; number < ReviewStore.MostReviews + 3; number++)
        {
            await FailAsync($"Xyzzy{number}", 120);
            clock.Advance(TimeSpan.FromMinutes(1));
        }

        Assert.Equal((ReviewStore.MostReviews, ReviewStore.MostReviews), (capture.Reviews.Count, Images.Length));
        Assert.DoesNotContain(capture.Reviews, review => review.Reading.ItemName == "Xyzzy0");
    }

    [Fact]
    public async Task Choosing_the_item_later_saves_the_price_with_the_date_it_was_seen()
    {
        await FailAsync("Xyzzy", 120);
        var seenAt = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromDays(2));
        Restart();

        var saved = capture.Resolve(capture.Reviews[0], Wheat, 120);

        Assert.Equal(120, saved?.Price);
        Restart();
        Assert.Equal((120, seenAt), (prices.Get(289), prices.DateOf(289)));
        Assert.Empty(capture.Reviews);
        Assert.Empty(Images);
    }

    [Fact]
    public async Task Choosing_the_item_later_never_replaces_a_newer_price()
    {
        prices.Set(289, 90);
        clock.Advance(TimeSpan.FromHours(1));
        await FailAsync("Xyzzy", 120);
        clock.Advance(TimeSpan.FromHours(1));
        await capture.HandleAsync(Reading("Blé", 90), Preview(), CaptureTrigger.Requested);

        Assert.Null(capture.Resolve(capture.Reviews[0], Wheat, 120));
        Assert.Equal((90, clock.GetUtcNow()), (prices.Get(289), prices.DateOf(289)));
        Assert.Empty(capture.Reviews);
    }

    [Fact]
    public async Task Undoing_gives_back_the_previous_price_and_its_date()
    {
        prices.Set(289, 90);
        var before = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromHours(1));
        await FailAsync("Xyzzy", 120);
        capture.Undo(capture.Resolve(capture.Reviews[0], Wheat, 120)!);

        Assert.Equal((90, before), (prices.Get(289), prices.DateOf(289)));
    }

    [Fact]
    public async Task A_missing_image_does_not_lose_the_reading()
    {
        await FailAsync("Xyzzy", 120);
        File.Delete(Assert.Single(Images));
        Restart();

        Assert.Null(capture.LoadImage(Assert.Single(capture.Reviews)));
    }

    [Fact]
    public async Task Works_offline_once_the_names_are_known()
    {
        var catalogue = new ItemCatalogue(dofusDb.Client(), data.Directory.CatalogueFile);
        await catalogue.RefreshAsync();
        dofusDb.IsOffline = true;
        Compose();

        Assert.IsType<CaptureOutcome.Saved>(await capture.HandleAsync(Reading("Ble", 120), Preview(), CaptureTrigger.Automatic));
    }

    [Theory]
    [InlineData(new long[] { 27948, 809723, 3288, 65956132 }, null, true)]
    [InlineData(new long[] { 84688, 60939, 9920, 41818744 }, null, true)]
    [InlineData(new long[] { 43, 979, 2397, 6190 }, null, false)]
    [InlineData(new long[] { 995, 10990, 39998 }, 315L, false)]
    [InlineData(new long[] { 999998, 24994, 239736 }, 2379L, false)]
    [InlineData(new long[] { 588, 3998, 67998, 1500006 }, 829L, false)]
    [InlineData(new long[] { 288 }, 7000L, true)]
    [InlineData(new long[] { 7442 }, 7000L, false)]
    [InlineData(new long[] { 288 }, null, false)]
    public async Task A_lot_far_below_the_others_or_the_average_waits_for_a_confirmation(long[] totals, long? average, bool isSuspicious)
    {
        var outcome = await capture.HandleAsync(Offers(average, totals), Preview(), CaptureTrigger.Automatic);

        Assert.Equal(isSuspicious, outcome is CaptureOutcome.ToReview { Review.Problem: CaptureProblem.PriceSuspicious });
        Assert.Equal(isSuspicious, prices.Get(289) is null);
    }

    [Fact]
    public async Task A_confirmed_price_is_not_questioned_again_even_after_a_restart()
    {
        var popup = Offers(7000, 288);
        await capture.HandleAsync(popup, Preview(), CaptureTrigger.Automatic);
        Assert.NotNull(capture.Resolve(capture.Reviews[0], Wheat, 288));
        capture.ForgetOpenPopup();

        Assert.IsNotType<CaptureOutcome.ToReview>(await capture.HandleAsync(popup, Preview(), CaptureTrigger.Automatic));
        Restart();
        Assert.IsNotType<CaptureOutcome.ToReview>(await capture.HandleAsync(popup, Preview(), CaptureTrigger.Automatic));
        Assert.Equal(288, prices.Get(289));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_corrected_or_ignored_popup_does_not_come_back(bool corrected)
    {
        var popup = Offers(7000, 288);
        await capture.HandleAsync(popup, Preview(), CaptureTrigger.Automatic);
        if (corrected) capture.Resolve(capture.Reviews[0], Wheat, 7288);
        else capture.Dismiss(capture.Reviews[0]);
        capture.ForgetOpenPopup();

        Assert.IsType<CaptureOutcome.AlreadyHandled>(await capture.HandleAsync(popup, Preview(), CaptureTrigger.Automatic));
        Assert.Empty(capture.Reviews);
        Assert.Equal(corrected ? 7288 : null, prices.Get(289));
    }

    private static AuctionReading Offers(long? average, params long[] totals) =>
        new("Blé", average, [.. totals.Select((total, index) => new LotOffer((int)Math.Pow(10, index), total))], [], new(default, default, 1));

    private static AuctionReading Reading(string name, long price) =>
        new(name, null, [new(1, price)], [], new(default, default, 1)) { Level = name == "Xyzzy" ? 160 : null, RawText = $"{name}\nNiv. 160" };

    private static PixelImage Preview()
    {
        var image = new PixelImage(40, 30);
        GameScene.Fill(image, image.Bounds, 0xFF1D2030);
        GameScene.Fill(image, new(5, 5, 10, 10), 0xFFE0A030);
        return image;
    }

    private async Task FailAsync(string name, long price) =>
        Assert.IsType<CaptureOutcome.ToReview>(await capture.HandleAsync(Reading(name, price), Preview(), CaptureTrigger.Requested));

    private void Restart()
    {
        database.Dispose();
        database = data.Open(clock);
        Compose();
    }

    private void Compose()
    {
        prices = new(database, clock);
        var catalogue = new ItemCatalogue(dofusDb.Client(), data.Directory.CatalogueFile);
        catalogue.LoadFromDisk();
        capture = new(prices, new(database), new(dofusDb.Client(), catalogue), new(database, new PngFiles()), clock);
    }
}
