using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Core.Trading;

public sealed record ListedSale(string ListedAt, string Date, long? ItemId, string ItemName, string? IconUrl, long Quantity, long Price, SaleState State)
{
    public bool HasSameItemAs(ListedSale other) => ItemId is { } id && other.ItemId is { } otherId ? id == otherId : ItemNameIndex.MayBeSameName(ItemName, other.ItemName);

    public bool HasSameTermsAs(ListedSale other) => ListedAt == other.ListedAt && Quantity == other.Quantity && Price == other.Price && State == other.State;

    public bool IsReadLike(ListedSale other) => ItemId == other.ItemId && ItemNameIndex.KeyOf(ItemName) == ItemNameIndex.KeyOf(other.ItemName);
}

public sealed record GameHistoryMatch(IReadOnlyList<ListedSale> Added, IReadOnlyList<HistoryRecord> Completed)
{
    public static GameHistoryMatch Between(IReadOnlyList<ListedSale> seen, string? character, IReadOnlyList<HistoryRecord> known)
    {
        if (character is not null) return Among([.. known.Where(record => record.Character is null || record.Character == character)], seen, character);
        return known.Select(record => record.Character).Append(null).Distinct()
            .Select(owner => Among([.. known.Where(record => record.Character is null || record.Character == owner)], seen, null))
            .MinBy(match => match.Added.Count)!;
    }

    private static GameHistoryMatch Among(IReadOnlyList<HistoryRecord> known, IReadOnlyList<ListedSale> seen, string? character)
    {
        var unseen = known.ToList();
        var unmatched = seen.ToList();
        var completed = new List<HistoryRecord>();
        Pair((sale, record) => sale.IsReadLike(record.Sale));
        Pair((sale, record) => sale.HasSameItemAs(record.Sale));
        return new([.. unmatched.Where(sale => !unseen.Exists(record => MayBeMisread(sale, record.Sale)))], completed);

        void Pair(Func<ListedSale, HistoryRecord, bool> isSame)
        {
            unmatched.RemoveAll(sale =>
            {
                var place = unseen.FindIndex(record => sale.HasSameTermsAs(record.Sale) && isSame(sale, record));
                if (place < 0) return false;
                var record = unseen[place];
                unseen.RemoveAt(place);
                var complete = record with
                {
                    Character = record.Character ?? character,
                    Sale = record.Sale.ItemId is null && sale.ItemId is not null ? record.Sale with { ItemId = sale.ItemId, ItemName = sale.ItemName, IconUrl = sale.IconUrl } : record.Sale,
                };
                if (complete != record) completed.Add(complete);
                return true;
            });
        }
    }

    private static bool MayBeMisread(ListedSale read, ListedSale known) =>
        read.HasSameItemAs(known) && read.Quantity == known.Quantity && read.State == known.State && GameSaleMatch.DifferByLookAlikes($"{read.ListedAt} {read.Price}", $"{known.ListedAt} {known.Price}");
}
