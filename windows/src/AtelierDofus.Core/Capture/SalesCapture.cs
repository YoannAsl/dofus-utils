using System.Globalization;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Core.Capture;

public enum SalesProblem
{
    CatalogueMissing,
    UnsoldItemsMixedIn,
    ReadingUncertain,
    DatesAmbiguous,
}

public abstract record SalesOutcome
{
    public sealed record Handled(GameSaleMatch Match, int Unread) : SalesOutcome;

    public sealed record NotSaved(SalesProblem Problem) : SalesOutcome;

    public sealed record NothingNew : SalesOutcome;
}

public sealed class SalesCapture(GameSaleStore sales, TradeLog log, ItemCatalogue catalogue, SettingsStore settings, TimeProvider? clock = null)
{
    private const string DateOrderSetting = "ventes-du-jeu-ordre-des-dates";

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly HashSet<SalesProblem> reported = [];
    private bool reportedUnread;

    public void ForgetOpenWindow()
    {
        reported.Clear();
        reportedUnread = false;
    }

    public SalesOutcome Handle(SalesHistoryReading reading)
    {
        sales.PickUpExternalChanges();
        log.PickUpExternalChanges();
        var crafted = CraftedItems.In(log.Trades);
        if (reading.Lines.Count == 0 || reading.Sold == 0 || crafted.IsEmpty) return new SalesOutcome.NothingNew();
        if (catalogue.Names is not { } names) return NotSaved(SalesProblem.CatalogueMissing);

        var now = clock.GetLocalNow().DateTime;
        var remembered = settings.Read(DateOrderSetting) is { } saved && Enum.TryParse<DateOrder>(saved, out var known) ? known : (DateOrder?)null;
        var (order, isProven) = WrittenDate.OrderOf(reading.Lines.Select(line => line.Date).OfType<WrittenDate>(), now, remembered);
        if (isProven && order != remembered) settings.Write(DateOrderSetting, order.ToString()!);

        var seen = new List<SeenSale>();
        var unread = 0;
        var undated = false;
        foreach (var line in reading.Lines)
        {
            if (crafted.Find(line.Names, names) is not var (item, isCertain)) continue;
            if (isCertain && line.IsReadable && order is null)
            {
                undated = true;
            }
            else if (isCertain && line.IsReadable && line.Date!.Value.In(order!.Value, now) is { } soldAt)
            {
                var date = new DateTimeOffset(soldAt, clock.LocalTimeZone.GetUtcOffset(soldAt));
                seen.Add(new(new(soldAt.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture), item.Id, line.Quantity!.Value, line.Amount!.Value), SiteDate.Of(date), item));
            }
            else if (!sales.All.Any(sale => sale.Row.ItemId == item.Id && (line.AmountsRead.Count == 0 || line.AmountsRead.Contains(sale.Row.Amount)) && (line.Quantity is null || sale.Row.Quantity == line.Quantity)))
            {
                unread++;
            }
        }

        if (undated) return NotSaved(SalesProblem.DatesAmbiguous);
        var mixesUnsoldItems = reading is { Unsold: > 0, ShowsOnlySales: false };
        if (mixesUnsoldItems || reading.Unsold is null || !reading.HasCheckedAmounts)
        {
            if (unread == 0 && !GameSaleMatch.HasNew(seen, sales.All)) return new SalesOutcome.NothingNew();
            return NotSaved(mixesUnsoldItems ? SalesProblem.UnsoldItemsMixedIn : SalesProblem.ReadingUncertain);
        }
        var match = seen.Count == 0 ? GameSaleMatch.Nothing : sales.Handle(seen, !reading.MayHideLines);
        var newlyUnread = reportedUnread ? 0 : unread + match.Doubtful;
        reportedUnread |= newlyUnread > 0;
        return match.Sales.Count > 0 || newlyUnread > 0 ? new SalesOutcome.Handled(match, newlyUnread) : new SalesOutcome.NothingNew();
    }

    private SalesOutcome NotSaved(SalesProblem problem) => reported.Add(problem) ? new SalesOutcome.NotSaved(problem) : new SalesOutcome.NothingNew();

    private sealed class CraftedItems
    {
        private readonly Dictionary<long, SessionItem> byId = [];
        private readonly Dictionary<string, SessionItem> byName = [];

        public bool IsEmpty => byId.Count == 0;

        public static CraftedItems In(IEnumerable<Trade> trades)
        {
            var crafted = new CraftedItems();
            foreach (var craft in trades.Where(trade => trade.Kind == TradeKind.Craft))
            {
                var item = new SessionItem(craft.ItemId, craft.ItemName, craft.IconId, craft.Level);
                crafted.byId.TryAdd(item.Id, item);
                crafted.byName.TryAdd(ItemNameIndex.KeyOf(item.Name), item);
            }
            return crafted;
        }

        public (SessionItem Item, bool IsCertain)? Find(IReadOnlyList<string> readings, ItemNameIndex names)
        {
            if (readings.Count == 0) return null;
            var found = readings.Select(reading => Find(reading, names)).ToList();
            if (found.TrueForAll(match => match == found[0])) return found[0];
            return found.OfType<(SessionItem Item, bool IsCertain)>().First() with { IsCertain = false };
        }

        private (SessionItem Item, bool IsCertain)? Find(string reading, ItemNameIndex names)
        {
            if (byName.TryGetValue(ItemNameIndex.KeyOf(reading), out var sameName)) return (sameName, true);
            if (names.Recognize(reading) is { } item) return byId.TryGetValue(item.Id, out var crafted) ? (crafted, true) : null;
            return names.Closest(reading, 1) is [var closest] && byId.TryGetValue(closest.Id, out var similar) ? (similar, false) : null;
        }
    }
}
