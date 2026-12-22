using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.App.ViewModels;

public sealed class PriceBook(PriceStore prices, KnownItemStore knownItems)
{
    private static readonly TimeSpan Recent = TimeSpan.FromDays(7);

    public long? Get(GameItem item) => prices.Get(item.Id);

    public long? Get(long itemId) => prices.Get(itemId);

    public static bool IsRecent(DateTimeOffset date) => DateTimeOffset.UtcNow - date < Recent;

    public DateTimeOffset? DateOf(GameItem item) => DateOf(item.Id);

    public DateTimeOffset? DateOf(long itemId) => prices.DateOf(itemId) is { } date && date > DateTimeOffset.UnixEpoch.AddYears(1) ? date : null;

    public void Set(GameItem item, long? price)
    {
        if (price is not null) knownItems.Remember([item]);
        prices.Set(item.Id, price);
    }
}
