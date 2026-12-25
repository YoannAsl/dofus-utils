using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.TreasureHunts;

namespace AtelierDofus.Core.Capture;

public abstract record WatchEvent
{
    public sealed record PopupRead(AuctionReading Reading, PixelRect Region, PixelImage Preview) : WatchEvent;

    public sealed record PopupClosed : WatchEvent;

    public sealed record SalesRead(SalesHistoryReading Reading, PixelRect Region) : WatchEvent;

    public sealed record SalesClosed : WatchEvent;

    public sealed record HuntRead(HuntReading Reading, MapPosition? Player, PixelImage? Picture) : WatchEvent;

    public sealed record HuntClosed : WatchEvent;
}

[Flags]
public enum WatchTargets
{
    None = 0,
    AuctionHouse = 1,
    TreasureHunts = 2,
    All = AuctionHouse | TreasureHunts,
}

public sealed class AuctionWatcher(IScreenTextReader reader, TimeProvider? clock = null, WatchTargets targets = WatchTargets.All)
{
    private const int MatchingReadsWhenClear = 2;
    private const int MatchingReadsWhenUnclear = 4;
    private const int MissesBeforeClosed = 2;
    private const int SearchPauseFactor = 4;
    private const long LargestAreaReadUpscaled = 1_200_000;
    private const int LargestPartWidth = 1280;
    private const int LargestPartHeight = 960;
    private const int PartOverlap = 480;
    private const double HuntHeadingUpscale = 2.5;
    private static readonly TimeSpan ShortestSearchPause = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan LongestSearchPause = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan LongestTimeUnread = TimeSpan.FromSeconds(10);

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly FrameMotion motion = new();
    private readonly SalesHistoryFollower sales = new(reader, clock ?? TimeProvider.System);
    private readonly HuntPanelFollower hunt = new(reader, clock ?? TimeProvider.System);
    private OpenPopup? popup;
    private DateTimeOffset nextSearch;
    private DateTimeOffset unreadSince = DateTimeOffset.MaxValue;
    private IReadOnlyList<PixelRect> suspects = [];
    private readonly List<AuctionReading> reported = [];
    private (PixelRect Area, PixelRect Overlay)? postponed;

    public PixelRect? PopupRegion => popup?.Region;

    public PixelRect? SalesRegion => sales.Region;

    public PixelRect? HuntRegion => hunt.Region;

    public WatchTargets Targets => targets;

    private bool WatchesAuctionHouse => targets.HasFlag(WatchTargets.AuctionHouse);

    private bool IsLookingForHunt => targets.HasFlag(WatchTargets.TreasureHunts) && hunt.IsLost;

    public async Task<WatchEvent?> ObserveAsync(PixelImage frame, PixelRect? overlay = null, CancellationToken cancellation = default)
    {
        motion.Observe(frame, overlay);
        if (postponed is { } hidden && overlay?.Intersects(hidden.Overlay) != true)
        {
            motion.MarkAsChanged(hidden.Area);
            postponed = null;
        }
        if (popup is not null && popup.Region.Intersect(frame.Bounds) != popup.Region) return Close();
        var isCovered = popup is not null && overlay?.Intersects(popup.Region) == true;
        if (popup is not null && !isCovered && await FollowAsync(popup, frame, cancellation).ConfigureAwait(false) is { } seen) return seen;
        var sold = await sales.FollowAsync(frame, overlay, cancellation).ConfigureAwait(false);
        if (sales is { IsUpToDate: true, Region: { } window }) motion.MarkAsRead(window);
        if (sold is not null) return sold;
        var hunted = await hunt.FollowAsync(frame, overlay, cancellation).ConfigureAwait(false);
        if (hunt is { IsUpToDate: true, Region: { } panel }) motion.MarkAsRead(panel);
        if (hunted is not null) return hunted;

        var isReadingWell = popup is { IsClear: true } && !isCovered;
        if (await SearchAsync(frame, overlay, onlyIfOverdue: isReadingWell, cancellation).ConfigureAwait(false) is { } found && (popup is null || found.Reading.IsClear))
        {
            popup = new(found.Region);
            popup.Accept(found, frame);
        }
        return null;
    }

    private WatchEvent Close()
    {
        popup = null;
        reported.Clear();
        return new WatchEvent.PopupClosed();
    }

    private async Task<PopupReading?> SearchAsync(PixelImage frame, PixelRect? overlay, bool onlyIfOverdue, CancellationToken cancellation)
    {
        var started = clock.GetUtcNow();
        var unread = motion.FindUnreadChange();
        if (unread is null || unreadSince > started) unreadSince = started;
        if (unread is null || started < nextSearch) return null;

        PopupReading? found;
        if (started - unreadSince >= LongestTimeUnread)
        {
            found = await FindPopupAsync(frame, unread.Value, overlay, cancellation).ConfigureAwait(false);
            motion.MarkAsRead(frame.Bounds);
            unreadSince = started;
        }
        else if (onlyIfOverdue)
        {
            return null;
        }
        else if (motion.FindSettledChange() is { } change)
        {
            found = await FindPopupAsync(frame, change, overlay, cancellation).ConfigureAwait(false);
            motion.MarkSettledChangeAsRead();
        }
        else if (suspects.Where(suspect => overlay?.Intersects(suspect) != true && motion.HasUnreadChangeIn(suspect)).ToList() is { Count: > 0 } changed)
        {
            found = await ReadBestPopupAsync(frame, changed, overlay, cancellation).ConfigureAwait(false);
            foreach (var suspect in changed) motion.MarkAsRead(suspect);
        }
        else
        {
            return null;
        }
        var ended = clock.GetUtcNow();
        nextSearch = ended + TimeSpan.FromTicks(Math.Clamp((ended - started).Ticks * SearchPauseFactor, ShortestSearchPause.Ticks, LongestSearchPause.Ticks));
        return found;
    }

    private async Task<PopupReading?> FindPopupAsync(PixelImage frame, PixelRect change, PixelRect? overlay, CancellationToken cancellation)
    {
        var region = change.Expand(300, 260, 300, 160).Intersect(frame.Bounds);
        var tried = new List<PixelRect>();
        PopupReading? best = null;
        var showsOnlyTheSales = false;

        async Task<OcrDocument> LookInAsync(PixelRect area)
        {
            var rough = WithoutKnownPopup(await reader.ReadAsync(frame, area, 1, cancellation).ConfigureAwait(false));
            if (targets.HasFlag(WatchTargets.TreasureHunts)) hunt.Notice(rough, frame);
            showsOnlyTheSales = sales.Notice(rough, frame) && !AuctionPopup.LikelyShowsPopup(rough);
            var candidates = AuctionPopup.FindCandidates(rough, frame.Bounds).Where(candidate => !tried.Exists(candidate.IsNearly)).ToList();
            tried.AddRange(candidates);
            var found = await ReadBestPopupAsync(frame, candidates, overlay, cancellation).ConfigureAwait(false);
            if (best is null || found is { Reading.IsClear: true }) best = found;
            return rough;
        }

        if (!WatchesAuctionHouse)
        {
            await FindHuntAsync(frame, region, cancellation).ConfigureAwait(false);
            return null;
        }
        if (overlay is { } cover && cover.Intersects(region)) Postpone(change, cover);
        var seen = await LookInAsync(region).ConfigureAwait(false);
        if (region.Area <= LargestAreaReadUpscaled)
        {
            if (best is null && !showsOnlyTheSales && AuctionPopup.MightShowPopup(seen)) best = await ReadBestPopupAsync(frame, [region], overlay, cancellation).ConfigureAwait(false);
        }
        else if (best is not { Reading.IsClear: true } && (seen.Lines.Count == 0 || AuctionPopup.LikelyShowsPopup(seen)))
        {
            foreach (var part in PartsOf(region))
            {
                await LookInAsync(part).ConfigureAwait(false);
                if (best is { Reading.IsClear: true }) break;
            }
        }
        suspects = tried;
        if (IsLookingForHunt) await FindHuntAsync(frame, region, cancellation).ConfigureAwait(false);
        return best;
    }

    private async Task FindHuntAsync(PixelImage frame, PixelRect region, CancellationToken cancellation)
    {
        foreach (var (area, scale) in HuntPanelFinder.FindCandidates(frame, region))
        {
            hunt.Notice(await reader.ReadAsync(frame, area, Math.Clamp((int)Math.Round(HuntHeadingUpscale / scale), 1, 4), cancellation).ConfigureAwait(false), frame);
            if (!IsLookingForHunt) return;
        }
    }

    private OcrDocument WithoutKnownPopup(OcrDocument document) =>
        popup is null ? document : new([.. document.Lines.Where(line => !popup.Region.Contains(line.Box.CenterX, line.Box.CenterY))]);

    private static IEnumerable<PixelRect> PartsOf(PixelRect region) =>
        from row in Split(region.Y, region.Height, LargestPartHeight)
        from column in Split(region.X, region.Width, LargestPartWidth)
        select new PixelRect(column.Start, row.Start, column.Length, row.Length);

    private static IEnumerable<(int Start, int Length)> Split(int start, int length, int longest)
    {
        if (length <= longest) return [(start, length)];
        var count = (length - PartOverlap + longest - PartOverlap - 1) / (longest - PartOverlap);
        var step = (length - PartOverlap) / count;
        return Enumerable.Range(0, count).Select(part => (start + part * step, part == count - 1 ? length - part * step : step + PartOverlap));
    }

    private async Task<PopupReading?> ReadBestPopupAsync(PixelImage frame, IReadOnlyList<PixelRect> regions, PixelRect? overlay, CancellationToken cancellation)
    {
        PopupReading? best = null;
        foreach (var region in regions)
        {
            if (await ReadBuyablePopupAsync(frame, region, cancellation).ConfigureAwait(false) is not { } found || IsAlreadyKnown(found) || overlay?.Intersects(found.Region) == true) continue;
            if (found.Reading.IsClear) return found;
            best ??= found;
        }
        return best;
    }

    private void Postpone(PixelRect area, PixelRect overlay) =>
        postponed = postponed is { } hidden ? (hidden.Area.Union(area), hidden.Overlay.Union(overlay)) : (area, overlay);

    private bool IsAlreadyKnown(PopupReading found) =>
        (popup is not null && popup.Region.Contains(found.Region.X + found.Region.Width / 2, found.Region.Y + found.Region.Height / 2)) || reported.Exists(found.Reading.SameTextAs);

    private async Task<PopupReading?> ReadBuyablePopupAsync(PixelImage frame, PixelRect region, CancellationToken cancellation) =>
        await AuctionPopup.ReadInAsync(reader, frame, region, cancellation).ConfigureAwait(false) is { Reading.ShowsBuyButtons: true } found ? found : null;

    private async Task<WatchEvent?> FollowAsync(OpenPopup open, PixelImage frame, CancellationToken cancellation)
    {
        if (open.LooksUnchangedIn(frame))
        {
            open.CountMatchingRead();
        }
        else if (await ReadBuyablePopupAsync(frame, open.Region, cancellation).ConfigureAwait(false) is { } reading)
        {
            open.Accept(reading, frame);
        }
        else if (open.CountMiss() >= MissesBeforeClosed)
        {
            return Close();
        }
        var stable = open.TakeStableReading();
        if (stable is not null) reported.Add(stable.Reading);
        return stable;
    }

    private sealed class OpenPopup(PixelRect region)
    {
        private PixelImage? lastReadPixels;
        private AuctionReading? reading;
        private int matchingReads;
        private int misses;
        private bool reported;

        public PixelRect Region { get; private set; } = region;

        public bool IsClear => reading is { IsClear: true };

        public bool LooksUnchangedIn(PixelImage frame) => lastReadPixels is not null && !PixelDifference.ShowsNewContent(lastReadPixels, frame, Region);

        public void CountMatchingRead() => matchingReads++;

        public void Accept(PopupReading found, PixelImage frame)
        {
            misses = 0;
            Region = found.Region;
            lastReadPixels = frame.Crop(Region);
            if (reading is not null && reading.SameTextAs(found.Reading))
            {
                matchingReads++;
                return;
            }
            reading = found.Reading;
            matchingReads = 1;
            reported = false;
        }

        public int CountMiss()
        {
            lastReadPixels = null;
            matchingReads = 0;
            return ++misses;
        }

        public WatchEvent.PopupRead? TakeStableReading()
        {
            if (reading is null || lastReadPixels is null || reported) return null;
            var needed = reading.IsClear ? MatchingReadsWhenClear : MatchingReadsWhenUnclear;
            if (matchingReads < needed) return null;
            reported = true;
            return new WatchEvent.PopupRead(reading, Region, lastReadPixels);
        }
    }
}
