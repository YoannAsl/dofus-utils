using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Core.Capture;

public enum CaptureTrigger
{
    Automatic,
    Requested,
}

public sealed record SavedPrice(GameItem Item, long Price, long? Previous, DateTimeOffset? PreviousDate);

public abstract record CaptureOutcome
{
    public sealed record Saved(SavedPrice Price) : CaptureOutcome;

    public sealed record ToReview(CaptureReview Review) : CaptureOutcome;

    public sealed record AlreadyHandled : CaptureOutcome;
}

public sealed class PriceCapture(PriceStore prices, KnownItemStore knownItems, MarketItemMatcher matcher, ReviewStore reviews, TimeProvider? clock = null)
{
    private static readonly TimeSpan LongestCatalogWait = TimeSpan.FromSeconds(6);

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly HashSet<(long ItemId, long Price)> undone = [];
    private readonly List<AuctionReading> settled = [];
    private (long ItemId, long Price)? lastAutomaticSave;
    private AuctionReading? lastAutomaticReview;

    public event Action? ReviewsChanged;

    public event Action? PricesChanged
    {
        add => prices.Changed += value;
        remove => prices.Changed -= value;
    }

    public IReadOnlyList<CaptureReview> Reviews => reviews.All;

    public async Task<CaptureOutcome> HandleAsync(AuctionReading reading, PixelImage preview, CaptureTrigger trigger, CancellationToken cancellation = default)
    {
        var seenAt = clock.GetUtcNow();
        var (item, catalogAnswered) = await FindItemAsync(reading, cancellation);
        var price = item is null ? null : PriceRules.FromReading(reading, item.Id);
        CaptureProblem? problem =
            !catalogAnswered ? CaptureProblem.CatalogUnavailable
            : item is null ? CaptureProblem.ItemUnknown
            : price is null ? CaptureProblem.PriceUnread
            : !reading.IsClear ? CaptureProblem.LotsToCheck
            : IsSuspicious(reading, item, price.Value) ? CaptureProblem.PriceSuspicious
            : null;

        return problem is { } unclear ? AddReview(reading, unclear, preview, seenAt, trigger) : Save(reading, item!, price!.Value, seenAt, trigger);
    }

    public void ForgetOpenPopup()
    {
        lastAutomaticSave = null;
        lastAutomaticReview = null;
    }

    public void Undo(SavedPrice saved)
    {
        undone.Add((saved.Item.Id, saved.Price));
        if (prices.Get(saved.Item.Id) != saved.Price) return;
        prices.Restore(saved.Item.Id, saved is { Previous: { } previous, PreviousDate: { } date } ? (previous, date) : null);
    }

    public long? SavedPriceOf(GameItem item) => prices.Get(item.Id);

    public PixelImage? LoadImage(CaptureReview review) => reviews.LoadImage(review);

    public SavedPrice? Resolve(CaptureReview review, GameItem item, long price)
    {
        var saved = Store(item, price, review.SeenAt);
        Dismiss(review);
        return saved;
    }

    public void Dismiss(CaptureReview review)
    {
        settled.Add(review.Reading);
        if (reviews.Remove(review)) ReviewsChanged?.Invoke();
    }

    public void PutBack(CaptureReview review, PixelImage? image)
    {
        settled.Remove(review.Reading);
        if (reviews.PutBack(review, image)) ReviewsChanged?.Invoke();
    }

    private static bool ShowsTheSameOffers(AuctionReading one, AuctionReading other) => one.ItemName == other.ItemName && one.Lots.SequenceEqual(other.Lots);

    private bool IsSuspicious(AuctionReading reading, GameItem item, long price)
    {
        var isCloseToTheSavedPrice = prices.Get(item.Id) is { } saved && PriceDoubt.AreClose(price, saved);
        return !isCloseToTheSavedPrice && PriceDoubt.About(reading) is not null;
    }

    private async Task<(GameItem? Item, bool CatalogAnswered)> FindItemAsync(AuctionReading reading, CancellationToken cancellation)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        patience.CancelAfter(LongestCatalogWait);
        try
        {
            return (await matcher.RecognizeAsync(reading.ItemName, reading.Level, patience.Token), true);
        }
        catch (HttpRequestException)
        {
            return (null, false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return (null, false);
        }
    }

    private CaptureOutcome Save(AuctionReading reading, GameItem item, long price, DateTimeOffset seenAt, CaptureTrigger trigger)
    {
        if (trigger == CaptureTrigger.Automatic)
        {
            if (lastAutomaticSave == (item.Id, price) || undone.Contains((item.Id, price))) return new CaptureOutcome.AlreadyHandled();
            lastAutomaticSave = (item.Id, price);
        }
        if (reviews.RemoveSameItem(reading)) ReviewsChanged?.Invoke();
        return Store(item, price, seenAt) is { } saved ? new CaptureOutcome.Saved(saved) : new CaptureOutcome.AlreadyHandled();
    }

    private SavedPrice? Store(GameItem item, long price, DateTimeOffset seenAt)
    {
        var before = new SavedPrice(item, price, prices.Get(item.Id), prices.DateOf(item.Id));
        knownItems.Remember([item]);
        return prices.SetAsSeen(item.Id, price, seenAt) ? before : null;
    }

    private CaptureOutcome AddReview(AuctionReading reading, CaptureProblem problem, PixelImage preview, DateTimeOffset seenAt, CaptureTrigger trigger)
    {
        if (trigger == CaptureTrigger.Automatic)
        {
            if (lastAutomaticReview?.SameTextAs(reading) == true || settled.Any(known => ShowsTheSameOffers(known, reading))) return new CaptureOutcome.AlreadyHandled();
            lastAutomaticReview = reading;
        }
        var review = reviews.Add(reading, problem, preview, seenAt);
        ReviewsChanged?.Invoke();
        return new CaptureOutcome.ToReview(review);
    }
}
