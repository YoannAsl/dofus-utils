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
