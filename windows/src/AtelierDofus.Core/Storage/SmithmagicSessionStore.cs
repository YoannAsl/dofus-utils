using AtelierDofus.Core.Items;

namespace AtelierDofus.Core.Storage;

public sealed record SessionItem(long Id, string Name, long? IconId, long? Level)
{
    public static SessionItem Of(GameItem item) => new(item.Id, item.Name, item.IconId, item.Level);
}

public sealed record SessionRune(long RuneId, long Count, double? FrozenPrice = null);

public sealed record SmithmagicSession(string Id, string StartedAt, string ReadName, SessionItem? Item, IReadOnlyList<SessionRune> Runes)
{
    public SmithmagicSession Using(long runeId, long count) => this with
    {
        Runes = count <= 0 ? [.. Runes.Where(rune => rune.RuneId != runeId)]
            : Runes.Any(rune => rune.RuneId == runeId) ? [.. Runes.Select(rune => rune.RuneId == runeId ? rune with { Count = count } : rune)]
            : [.. Runes, new(runeId, count)],
    };

    public long CountOf(long runeId) => Runes.FirstOrDefault(rune => rune.RuneId == runeId)?.Count ?? 0;

    public static SmithmagicSession Of(Trade trade) => new(
        trade.Id,
        trade.Date,
        trade.ItemName,
        new(trade.ItemId, trade.ItemName, trade.IconId, trade.Level),
        [.. trade.Runes.Select(rune => new SessionRune(rune.RuneId, rune.Count, rune.UnitPrice))]);

    public Trade? ToTrade(Func<long, long?> readPrice)
    {
        var runes = Runes.Where(rune => rune.Count > 0).Select(rune => (rune.RuneId, rune.Count, Price: rune.FrozenPrice ?? readPrice(rune.RuneId))).ToList();
        if (Item is null || runes.Count == 0 || runes.Any(rune => rune.Price is null)) return null;
        var total = runes.Sum(rune => rune.Count * rune.Price!.Value);
        return new(Id, StartedAt, TradeKind.Smithmagic, Item.Id, Item.Name, Item.IconId, Item.Level, 1, (long)Text.Rounding.Whole(total), 0, [.. runes.Select(rune => new TradeRune(rune.RuneId, rune.Count, rune.Price!.Value))]);
    }
}

public sealed class SmithmagicSessionStore(AtelierDatabase database, TradeLog log) : SharedTables<IReadOnlyList<SmithmagicSession>>(database)
{
    public IReadOnlyList<SmithmagicSession> All => Content;

    public SmithmagicSession? Find(string? id) => All.FirstOrDefault(session => session.Id == id);

    public void Save(SmithmagicSession session) => Write(() => Upsert(session));

    public void Delete(string id) => Write(() => DeleteRow(id));

    public void PutFirst(SmithmagicSession session) => Write(() =>
    {
        DeleteRow(session.Id);
        Upsert(session);
    });

    public void SaveAsTrade(SmithmagicSession session, Trade trade)
    {
        Write(() =>
        {
            TradeLog.Upsert(Database, trade);
            DeleteRow(session.Id);
        });
        log.Reload();
    }

    protected override IReadOnlyList<SmithmagicSession> Read()
    {
        var runes = Database
            .Query("SELECT session_id, rune_id, count, frozen_price FROM smithmagic_session_runes ORDER BY session_id, position",
                row => (Owner: row.GetString(0), Rune: new SessionRune(row.GetInt64(1), row.GetInt64(2), row.IsDBNull(3) ? null : row.GetDouble(3))))
            .Where(row => row.Rune.Count > 0 && GameData.IsSmithmagicRune(row.Rune.RuneId))
            .ToLookup(row => row.Owner, row => row.Rune);
        return Database.Query("SELECT id, started_at, read_name, item_id, item_name, icon_id, level FROM smithmagic_sessions ORDER BY rowid DESC", row => new SmithmagicSession(
            row.GetString(0),
            row.GetString(1),
            row.GetString(2),
            row.IsDBNull(3) || row.IsDBNull(4) ? null : new(row.GetInt64(3), row.GetString(4), TradeLog.OptionalId(row, 5), TradeLog.OptionalId(row, 6)),
            [.. runes[row.GetString(0)]]));
    }

    private void DeleteRow(string id) => Database.Execute("DELETE FROM smithmagic_sessions WHERE id = $id", ("$id", id));

    private void Upsert(SmithmagicSession session)
    {
        Database.Execute(
            """
            INSERT INTO smithmagic_sessions (id, started_at, read_name, item_id, item_name, icon_id, level) VALUES ($id, $startedAt, $readName, $itemId, $itemName, $iconId, $level)
            ON CONFLICT (id) DO UPDATE SET started_at = excluded.started_at, read_name = excluded.read_name, item_id = excluded.item_id, item_name = excluded.item_name, icon_id = excluded.icon_id, level = excluded.level
            """,
            ("$id", session.Id), ("$startedAt", session.StartedAt), ("$readName", session.ReadName),
            ("$itemId", session.Item?.Id), ("$itemName", session.Item?.Name), ("$iconId", session.Item?.IconId), ("$level", session.Item?.Level));
        Database.Execute("DELETE FROM smithmagic_session_runes WHERE session_id = $id", ("$id", session.Id));
        foreach (var (position, rune) in session.Runes.Index())
        {
            Database.Execute("INSERT INTO smithmagic_session_runes (session_id, position, rune_id, count, frozen_price) VALUES ($id, $position, $runeId, $count, $price)",
                ("$id", session.Id), ("$position", position), ("$runeId", rune.RuneId), ("$count", rune.Count), ("$price", rune.FrozenPrice));
        }
    }
}
