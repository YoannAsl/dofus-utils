using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.Capture;

public abstract record WatchEvent
{
    public sealed record PopupRead(AuctionReading Reading, PixelRect Region, PixelImage Preview) : WatchEvent;

    public sealed record PopupClosed : WatchEvent;
}

public sealed class AuctionWatcher(IScreenTextReader reader, TimeProvider? clock = null)
{
    private const int MatchingReadsWhenClear = 2;
    private const int MatchingReadsWhenUnclear = 4;
    private const int MissesBeforeClosed = 2;
    private const int SearchPauseFactor = 4;
    private const long LargestAreaReadUpscaled = 1_200_000;
    private static readonly TimeSpan ShortestSearchPause = TimeSpan.FromMilliseconds(600);

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly FrameMotion motion = new();
    private OpenPopup? popup;
    private DateTimeOffset nextSearch;

    public PixelRect? PopupRegion => popup?.Region;

    public async Task<WatchEvent?> ObserveAsync(PixelImage frame, PixelRect? overlay = null, CancellationToken cancellation = default)
    {
        motion.Observe(frame, overlay);
        if (popup is not null && popup.Region.Intersect(frame.Bounds) != popup.Region)
        {
            popup = null;
            return new WatchEvent.PopupClosed();
        }
        return popup is null ? await SearchAsync(frame, cancellation).ConfigureAwait(false) : await FollowAsync(popup, frame, cancellation).ConfigureAwait(false);
    }

    private async Task<WatchEvent?> SearchAsync(PixelImage frame, CancellationToken cancellation)
    {
        var started = clock.GetUtcNow();
        if (started < nextSearch || motion.FindSettledChange() is not { } change) return null;

        var region = change.Expand(300, 260, 300, 160).Intersect(frame.Bounds);
        var found = await FindPopupAsync(frame, region, cancellation).ConfigureAwait(false);
        motion.MarkSettledChangeAsRead();
        var ended = clock.GetUtcNow();
        nextSearch = ended + TimeSpan.FromTicks(Math.Max(ShortestSearchPause.Ticks, (ended - started).Ticks * SearchPauseFactor));
        if (found is null) return null;

        popup = new(found.Region);
        popup.Accept(found, frame);
        return null;
    }

    private async Task<PopupReading?> FindPopupAsync(PixelImage frame, PixelRect region, CancellationToken cancellation)
    {
        var rough = await reader.ReadAsync(frame, region, 1, cancellation).ConfigureAwait(false);
        if (AuctionPopup.Locate(rough, frame.Bounds) is { } located && await ReadBuyablePopupAsync(frame, located, cancellation).ConfigureAwait(false) is { } found) return found;
        var deservesACloserLook = region.Area <= LargestAreaReadUpscaled && AuctionPopup.MightShowPopup(rough);
        return deservesACloserLook ? await ReadBuyablePopupAsync(frame, region, cancellation).ConfigureAwait(false) : null;
    }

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
            popup = null;
            return new WatchEvent.PopupClosed();
        }
        return open.TakeStableReading();
    }

    private sealed class OpenPopup(PixelRect region)
    {
        private PixelImage? lastReadPixels;
        private AuctionReading? reading;
        private int matchingReads;
        private int misses;
        private bool reported;

        public PixelRect Region { get; private set; } = region;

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

        public WatchEvent? TakeStableReading()
        {
            if (reading is null || lastReadPixels is null || reported) return null;
            var needed = reading.IsClear ? MatchingReadsWhenClear : MatchingReadsWhenUnclear;
            if (matchingReads < needed) return null;
            reported = true;
            return new WatchEvent.PopupRead(reading, Region, lastReadPixels);
        }
    }
}
