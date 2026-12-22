using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.App.ViewModels;

public sealed class PriceBook(PriceStore prices, KnownItemStore knownItems)
{
    public long? Get(GameItem item) => prices.Get(item.Id);

    public long? Get(long itemId) => prices.Get(itemId);

    public DateTimeOffset? DateOf(GameItem item) => prices.DateOf(item.Id) is { } date && date > DateTimeOffset.UnixEpoch.AddYears(1) ? date : null;

    public void Set(GameItem item, long? price)
    {
        if (price is not null) knownItems.Remember([item]);
        prices.Set(item.Id, price);
    }
}
