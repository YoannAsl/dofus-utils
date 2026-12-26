using System.Globalization;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Core.Capture;

internal sealed partial class GameHistoryRecorder(GameHistoryStore history, TimeZoneInfo zone)
{
    private const int ShortestName = 3;
    private static readonly TimeSpan AroundTheView = TimeSpan.FromHours(4);

    private readonly ScrolledList list = new();
    private readonly Dictionary<string, GameItem?> recognized = [];
    private ItemNameIndex? recognizedWith;
    private Account? owner;

    public void ForgetOpenWindow() => list.Forget();

    public void Record(SalesHistoryReading reading, Account? account, ItemNameIndex names, DateOrder order, DateTime now)
    {
        if (account != owner) list.Forget();
        owner = account;
        if (reading.Lines.Count == 0 || !reading.AgreesWithCounters) return;
        if (names != recognizedWith) recognized.Clear();
        recognizedWith = names;

        var top = reading.Lines[0].Y;
        var view = new ListedSale?[PlaceOf(reading.Lines[^1]) + 1];
        foreach (var line in reading.Lines) view[PlaceOf(line)] = SaleIn(line, reading, names, order, now);
        var rows = list.Add(view, reading);
        var visible = view.OfType<ListedSale>().Select(sale => DateTime.Parse(sale.ListedAt, CultureInfo.InvariantCulture)).ToList();
        if (visible.Count == 0) return;
        var (first, last) = (Written(visible.Min() - AroundTheView), Written(visible.Max() + AroundTheView));
        history.Record([.. rows.Where(sale => string.CompareOrdinal(sale.ListedAt, first) >= 0 && string.CompareOrdinal(sale.ListedAt, last) <= 0)], first, last, account?.Character);

        int PlaceOf(SalesLine line) => (int)Math.Round((line.Y - top) / reading.RowHeight);
    }

    private ListedSale? SaleIn(SalesLine line, SalesHistoryReading reading, ItemNameIndex names, DateOrder order, DateTime now)
    {
        if (!line.IsReadable || (line.State == SaleState.Sold && (!reading.HasCheckedAmounts || reading.Unsold is null))) return null;
        if (line.Date!.Value.In(order, now) is not { } listedAt || ItemIn(line.Names, names) is not var (id, name, icon)) return null;
        var date = new DateTimeOffset(listedAt, zone.GetUtcOffset(listedAt));
        return new(Written(listedAt), SiteDate.Of(date), id, name, icon, line.Quantity!.Value, line.Amount!.Value, line.State!.Value);
    }

    private static string Written(DateTime date) => date.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);

    private (long? Id, string Name, string? IconUrl)? ItemIn(IReadOnlyList<string> readings, ItemNameIndex names)
    {
        var cleaned = readings.Select(reading => LostEnd().Replace(reading, "…")).ToList();
        var items = cleaned.Select(reading => Recognize(reading, names)).OfType<GameItem>().DistinctBy(item => item.Id).ToList();
        if (items is [var item]) return cleaned.TrueForAll(reading => Recognize(reading, names) is not null || names.Closest(reading, 1) is [var closest] && closest.Id == item.Id) ? (item.Id, item.Name, item.IconUrl) : null;
        if (items.Count > 1 || cleaned.Select(ItemNameIndex.KeyOf).Distinct().ToList() is not [{ Length: >= ShortestName }]) return null;
        return (null, cleaned[0], null);
    }

    private GameItem? Recognize(string reading, ItemNameIndex names) =>
        recognized.TryGetValue(reading, out var known) ? known : recognized[reading] = names.Recognize(reading);

    [GeneratedRegex(@"\s*(?:[.…„,_—-]{2,}|[…—])\s*$")]
    private static partial Regex LostEnd();
}
