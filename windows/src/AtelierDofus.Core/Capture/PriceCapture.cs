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

public enum CaptureProblem
{
    ItemUnknown,
    CatalogUnavailable,
    PriceUnread,
    LotsToCheck,
}

public sealed record SavedPrice(GameItem Item, long Price, long? Previous);

public sealed record CaptureReview(AuctionReading Reading, PixelImage Preview, IReadOnlyList<GameItem> Candidates, CaptureProblem Problem);

public abstract record CaptureOutcome
{
    public sealed record Saved(SavedPrice Price) : CaptureOutcome;

    public sealed record ToReview(CaptureReview Review) : CaptureOutcome;

    public sealed record AlreadyHandled : CaptureOutcome;
}

public sealed class PriceCapture(PriceStore prices, KnownItemStore knownItems, MarketItemMatcher matcher)
{
    private const int ReviewsKept = 20;
    private static readonly TimeSpan LongestCatalogWait = TimeSpan.FromSeconds(6);

    private readonly List<CaptureReview> reviews = [];
    private readonly HashSet<(long ItemId, long Price)> undone = [];
    private (long ItemId, long Price)? lastAutomaticSave;
    private AuctionReading? lastAutomaticReview;

    public event Action? ReviewsChanged;

    public IReadOnlyList<CaptureReview> Reviews => reviews;

    public async Task<CaptureOutcome> HandleAsync(AuctionReading reading, PixelImage preview, CaptureTrigger trigger, CancellationToken cancellation = default)
    {
        var (candidates, catalogAnswered) = await FindItemsAsync(reading.ItemName, cancellation);
        var item = candidates is [var only] ? only : null;
        var price = item is null ? null : PriceRules.FromReading(reading, item.Id);
        CaptureProblem? problem =
            !catalogAnswered ? CaptureProblem.CatalogUnavailable
            : item is null ? CaptureProblem.ItemUnknown
            : price is null ? CaptureProblem.PriceUnread
            : !reading.IsClear ? CaptureProblem.LotsToCheck
            : null;

        return problem is { } unclear ? AddReview(new(reading, preview, candidates, unclear), trigger) : Save(reading, item!, price!.Value, trigger);
    }

    public void ForgetOpenPopup()
    {
        lastAutomaticSave = null;
        lastAutomaticReview = null;
    }

    public void Undo(SavedPrice saved)
    {
        undone.Add((saved.Item.Id, saved.Price));
        if (prices.Get(saved.Item.Id) == saved.Price) prices.Set(saved.Item.Id, saved.Previous);
    }

    public SavedPrice Resolve(CaptureReview review, GameItem item, long price)
    {
        Dismiss(review);
        return Store(item, price);
    }

    public void Dismiss(CaptureReview review)
    {
        if (reviews.Remove(review)) ReviewsChanged?.Invoke();
    }

    private async Task<(IReadOnlyList<GameItem> Items, bool CatalogAnswered)> FindItemsAsync(string? name, CancellationToken cancellation)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        patience.CancelAfter(LongestCatalogWait);
        try
        {
            return (await matcher.FindAsync(name, patience.Token), true);
        }
        catch (HttpRequestException)
        {
            return ([], false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return ([], false);
        }
    }

    private CaptureOutcome Save(AuctionReading reading, GameItem item, long price, CaptureTrigger trigger)
    {
        if (trigger == CaptureTrigger.Automatic)
        {
            if (lastAutomaticSave == (item.Id, price) || undone.Contains((item.Id, price))) return new CaptureOutcome.AlreadyHandled();
            lastAutomaticSave = (item.Id, price);
        }
        if (reviews.RemoveAll(older => older.Reading.ItemName == reading.ItemName) > 0) ReviewsChanged?.Invoke();
        return new CaptureOutcome.Saved(Store(item, price));
    }

    private SavedPrice Store(GameItem item, long price)
    {
        var saved = new SavedPrice(item, price, prices.Get(item.Id));
        knownItems.Remember([item]);
        prices.Set(item.Id, price);
        return saved;
    }

    private CaptureOutcome AddReview(CaptureReview review, CaptureTrigger trigger)
    {
        if (trigger == CaptureTrigger.Automatic)
        {
            if (lastAutomaticReview?.SameTextAs(review.Reading) == true) return new CaptureOutcome.AlreadyHandled();
            lastAutomaticReview = review.Reading;
        }
        reviews.RemoveAll(older => older.Reading.ItemName == review.Reading.ItemName);
        reviews.Insert(0, review);
        if (reviews.Count > ReviewsKept) reviews.RemoveAt(reviews.Count - 1);
        ReviewsChanged?.Invoke();
        return new CaptureOutcome.ToReview(review);
    }
}
