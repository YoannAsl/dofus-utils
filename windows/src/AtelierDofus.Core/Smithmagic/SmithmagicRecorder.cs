using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Smithmagic;

public sealed class SmithmagicRecorder(SmithmagicSessionStore sessions, TradeLog log, DofusDbClient dofusDb, TimeProvider? clock = null)
{
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(30);

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly List<TrackedItem> seenItems = [];
    private RuneStockTracker stocks = new();
    private TrackedItem? inForge;
    private bool isItemKnownFromTheStart;

    public event Action? Changed;

    public SessionItem? ChosenItem { get; private set; }
    public string ItemInForge { get; private set; } = "";
    public bool AreStocksRead { get; private set; }

    public void Choose(SessionItem? item) => ChosenItem = item;

    public void Start() => Start(ChosenItem, null, ChosenItem is not null);

    public void Resume(SmithmagicSession session) => Start(session.Item, session.Id, true);

    public void LeaveForge() => stocks.LeaveForge();

    public void Handle(ForgeReading reading)
    {
        if (reading.Rows.Count == 0) return;
        var tracked = Track(ForgeItem.Of(reading));
        ItemInForge = tracked.Item?.Name ?? tracked.Forge.Name;
        AreStocksRead = reading.Rows.Any(row => row.Stock.Any(stock => stock is not null));
        var uses = stocks.Follow(reading);
        if (uses.Count > 0) Record(tracked, uses);
        Changed?.Invoke();
    }

    private void Start(SessionItem? item, string? sessionId, bool isItemKnown)
    {
        stocks = new();
        seenItems.Clear();
        inForge = null;
        isItemKnownFromTheStart = isItemKnown;
        if (isItemKnown) seenItems.Add(new() { Item = item, SessionId = sessionId });
        ItemInForge = "";
        AreStocksRead = false;
        Changed?.Invoke();
    }

    private TrackedItem Track(ForgeItem read)
    {
        bool IsRead(TrackedItem tracked) => isItemKnownFromTheStart || tracked.Forge.IsSameAs(read);
        var tracked = inForge is not null && IsRead(inForge) ? inForge : seenItems.Find(IsRead);
        if (tracked is null) seenItems.Add(tracked = new() { Forge = read });
        else tracked.Forge = tracked.Forge.CompletedBy(read);
        inForge = tracked;
        _ = IdentifyAsync(tracked);
        return tracked;
    }

    private async Task IdentifyAsync(TrackedItem tracked)
    {
        var forge = tracked.Forge;
        if (tracked.Item is not null || (forge.Ranges.Count <= tracked.RangesTried && (forge.Name.Length == 0 || tracked.IsNameTried))) return;
        var found = KnownCraft(forge.Name, ForgeItem.IsExactName) ?? await FindAsync(tracked, forge) ?? KnownCraft(forge.Name, ForgeItem.IsSameName);
        if (found is null || tracked.Item is not null) return;
        tracked.Item = found;
        if (sessions.Find(tracked.SessionId) is { Item: null } session) sessions.Save(session with { Item = found });
        if (tracked != inForge) return;
        ItemInForge = found.Name;
        Changed?.Invoke();
    }

    private SessionItem? KnownCraft(string name, Func<string, string, bool> matches) =>
        log.Trades.FirstOrDefault(trade => matches(trade.ItemName, name)) is { } trade ? new(trade.ItemId, trade.ItemName, trade.IconId, trade.Level) : null;

    private async Task<SessionItem?> FindAsync(TrackedItem tracked, ForgeItem forge)
    {
        if (clock.GetUtcNow() < tracked.NextLookup) return null;
        tracked.RangesTried = forge.Ranges.Count;
        tracked.IsNameTried = forge.Name.Length > 0;
        try
        {
            foreach (var ranges in forge.IdentifyingRanges())
            {
                if (forge.BestMatch(await dofusDb.FindEquipmentByRangesAsync(ranges)) is { } match) return SessionItem.Of(match);
            }
            if (forge.Name.Length == 0) return null;
            return (await dofusDb.SearchEquipmentAsync(forge.Name)).FirstOrDefault(item => ForgeItem.IsExactName(item.Name, forge.Name)) is { } named ? SessionItem.Of(named) : null;
        }
        catch (HttpRequestException)
        {
            tracked.RangesTried = 0;
            tracked.IsNameTried = false;
            tracked.NextLookup = clock.GetUtcNow() + PauseAfterFailure;
            return null;
        }
    }

    private void Record(TrackedItem tracked, IReadOnlyList<RuneUse> uses)
    {
        var open = sessions.Find(tracked.SessionId) ?? sessions.All.FirstOrDefault(session => tracked.Item is not null && session.Item?.Id == tracked.Item.Id);
        var session = open ?? new SmithmagicSession(Guid.NewGuid().ToString(), SiteDate.Now(clock), tracked.Forge.Name, tracked.Item, []);
        foreach (var use in uses) session = session.Using(use.RuneId, session.CountOf(use.RuneId) + use.Count);
        if (open is null && session.Runes.Count == 0) return;
        tracked.SessionId = session.Id;
        sessions.Save(session);
    }

    private sealed class TrackedItem
    {
        public ForgeItem Forge { get; set; } = ForgeItem.Unread;
        public SessionItem? Item { get; set; }
        public string? SessionId { get; set; }
        public int RangesTried { get; set; }
        public bool IsNameTried { get; set; }
        public DateTimeOffset NextLookup { get; set; }
    }
}
