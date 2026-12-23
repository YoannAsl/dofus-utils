using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.TreasureHunts;

namespace AtelierDofus.Core.Capture;

internal sealed class HuntPanelFollower(IScreenTextReader reader, TimeProvider clock)
{
    private const int PauseFactor = 4;
    private const int ReadsBeforeGivingUp = 3;
    private const int RestlessLooks = 5;
    private static readonly TimeSpan ShortestPause = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(4);

    private OpenPanel? open;
    private HuntReading? reported;
    private DateTimeOffset nextRead;

    public PixelRect? Region => open?.Region;

    public bool IsLost => open is null or { Misses: > 0 };

    public bool IsUpToDate => open is { IsRead: true };

    public void Notice(OcrDocument rough, PixelImage frame)
    {
        if (HuntPanelParser.FindArea(rough) is not { } found) return;
        var area = found.Area.Intersect(frame.Bounds);
        if (open is not null && open.Misses == 0) return;
        open = new(area, frame.Crop(area), found.Scale, frame.Crop(PlayerPosition.AreaIn(frame)));
    }

    public async Task<WatchEvent?> FollowAsync(PixelImage frame, PixelRect? overlay, CancellationToken cancellation)
    {
        if (open is not { } panel) return null;
        if (panel.Region.Intersect(frame.Bounds) != panel.Region) return Close();
        if (overlay?.Intersects(panel.Region) == true) return null;
        if (panel.LooksDifferentIn(frame))
        {
            panel.Remember(frame);
            if (panel.ChangedLooks < RestlessLooks) return null;
        }
        var started = clock.GetUtcNow();
        if (panel.IsRead || started < nextRead) return null;

        var reading = await HuntPanelReader.ReadAsync(reader, frame, panel.ReadArea, panel.Scale, cancellation).ConfigureAwait(false);
        var player = reading?.Panel is null ? null : await PlayerPosition.ReadAsync(reader, panel.Corner, cancellation).ConfigureAwait(false);
        reader.ReleaseBuffers();
        var ended = clock.GetUtcNow();
        nextRead = ended + TimeSpan.FromTicks(Math.Clamp((ended - started).Ticks * PauseFactor, ShortestPause.Ticks, LongestPause.Ticks));

        if (reading is null) return ++panel.Misses >= ReadsBeforeGivingUp ? Close() : null;
        if (reading.Panel is null && ++panel.UnclearReads < ReadsBeforeGivingUp) return null;
        panel.Accept(reading, frame);
        if (IsSameAsReported(reading)) return null;
        reported = reading;
        return new WatchEvent.HuntRead(reading, player, reading.ShowsOnlyThePanel ? frame.Crop(reading.Region) : null);
    }

    private bool IsSameAsReported(HuntReading reading) => reported is not null
        && (reading.Panel is { } panel ? reported.Panel?.ShowsTheSameAs(panel) == true : reported.Panel is null && reported.Problem == reading.Problem);

    private WatchEvent? Close()
    {
        open = null;
        if (reported is null) return null;
        reported = null;
        return new WatchEvent.HuntClosed();
    }

    private sealed class OpenPanel(PixelRect region, PixelImage pixels, double scale, PixelImage corner)
    {
        private PixelImage pixels = pixels;

        public PixelRect Region { get; private set; } = region;

        public PixelRect ReadArea { get; private set; } = region;

        public double Scale { get; } = scale;

        public PixelImage Corner { get; private set; } = corner;

        public bool IsRead { get; private set; }

        public int Misses { get; set; }

        public int UnclearReads { get; set; }

        public int ChangedLooks { get; private set; }

        public bool LooksDifferentIn(PixelImage frame)
        {
            if (PixelDifference.ShowsNewText(pixels, frame, Region, Region)) return true;
            ChangedLooks = 0;
            return false;
        }

        public void Remember(PixelImage frame)
        {
            if (IsRead)
            {
                Corner = frame.Crop(PlayerPosition.AreaIn(frame));
                UnclearReads = 0;
            }
            pixels = frame.Crop(Region);
            IsRead = false;
            ChangedLooks++;
        }

        public void Accept(HuntReading reading, PixelImage frame)
        {
            Region = reading.Region;
            if (reading.Panel is not null) ReadArea = HuntPanelParser.AreaToReadAgain(Region, Scale).Intersect(frame.Bounds);
            pixels = frame.Crop(Region);
            IsRead = true;
            Misses = 0;
            ChangedLooks = 0;
        }
    }
}
