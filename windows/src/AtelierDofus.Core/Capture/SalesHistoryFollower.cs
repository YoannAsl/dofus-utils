using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.Capture;

internal sealed class SalesHistoryFollower(IScreenTextReader reader, TimeProvider clock)
{
    private const int PauseFactor = 4;
    private static readonly int[] Insets = [0, 3, 6];
    private static readonly TimeSpan ShortestPause = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(4);

    private OpenWindow? window;
    private DateTimeOffset nextRead;

    public PixelRect? Region => window?.Region;

    public bool IsUpToDate => window is { IsRead: true };

    public bool Notice(OcrDocument rough, PixelImage frame)
    {
        if (SalesHistoryParser.FindTable(rough) is not { } table) return false;
        var region = RegionOf(table, rough).Intersect(frame.Bounds);
        if (window is null || !window.Region.IsNearly(region)) window = new(region, table, frame.Crop(region));
        return true;
    }

    public async Task<WatchEvent?> FollowAsync(PixelImage frame, PixelRect? overlay, CancellationToken cancellation)
    {
        if (window is not { } open) return null;
        if (open.Region.Intersect(frame.Bounds) != open.Region) return Close();
        if (overlay?.Intersects(open.Region) == true) return null;
        if (open.ShowsNewTextIn(frame))
        {
            open.Remember(frame);
            return null;
        }
        var started = clock.GetUtcNow();
        if (open.IsRead || started < nextRead) return null;

        var rough = await reader.ReadAsync(frame, open.Region, 1, cancellation).ConfigureAwait(false);
        if (SalesHistoryParser.FindTable(rough) is not { } table || !RegionOf(table, rough).Intersect(frame.Bounds).IsNearly(open.Region)) return Close();
        var reading = await ReadAsync(frame, open.Region, cancellation).ConfigureAwait(false);
        reader.ReleaseBuffers();
        var ended = clock.GetUtcNow();
        nextRead = ended + TimeSpan.FromTicks(Math.Clamp((ended - started).Ticks * PauseFactor, ShortestPause.Ticks, LongestPause.Ticks));
        open.IsRead = true;
        return reading is null ? null : new WatchEvent.SalesRead(reading, open.Region);
    }

    private async Task<SalesHistoryReading?> ReadAsync(PixelImage frame, PixelRect region, CancellationToken cancellation)
    {
        var rounds = new List<SalesHistoryReading>();
        foreach (var inset in Insets)
        {
            var area = region.Expand(-inset, -inset, -inset, -inset);
            OcrDocument[] looks =
            [
                await reader.ReadAsync(frame, area, 2, cancellation).ConfigureAwait(false),
                await reader.ReadAsDarkOnLightAsync(frame, area, 2, cancellation).ConfigureAwait(false),
                await reader.ReadAsDarkOnLightAsync(frame, area, 3, cancellation).ConfigureAwait(false),
            ];
            var readings = looks.Select(look => SalesHistoryParser.Parse(look, frame)).OfType<SalesHistoryReading>().ToList();
            if (readings.Count > 0) rounds.Add(SalesHistoryReading.Agreed(readings));
            if (rounds.Count > 0 && SalesHistoryReading.Combined(rounds) is { IsComplete: true } complete) return complete;
        }
        return rounds.Count == 0 ? null : SalesHistoryReading.Combined(rounds);
    }

    private WatchEvent Close()
    {
        window = null;
        return new WatchEvent.SalesClosed();
    }

    private static PixelRect RegionOf(SalesTable table, OcrDocument rough)
    {
        const double left = -449, top = -99, right = 431, belowFooter = 45, usualHeight = 510;
        var footers = rough.Lines.SelectMany(line => line.Words).Where(word => word.Box.X > table.CategoryHeader.X && word.Box.X < table.Across(right) && word.Box.Y > table.Down(0) && word.Text.Contains("nvendus", StringComparison.OrdinalIgnoreCase)).ToList();
        var bottom = footers.Count == 0 ? usualHeight : (footers[0].Box.CenterY - table.Down(0)) / table.Scale + belowFooter;
        return table.Area(left, top, right, bottom);
    }

    private sealed class OpenWindow(PixelRect region, SalesTable table, PixelImage pixels)
    {
        private readonly PixelRect list = PixelRect.FromEdges(region.X, (int)table.Down(0), region.Right, region.Bottom);
        private readonly PixelRect filter = SalesHistoryParser.FilterArea(table);
        private PixelImage pixels = pixels;

        public PixelRect Region { get; } = region;

        public bool IsRead { get; set; }

        public bool ShowsNewTextIn(PixelImage frame) => PixelDifference.ShowsNewText(pixels, frame, Region, list) || PixelDifference.ShowsNewText(pixels, frame, Region, filter);

        public void Remember(PixelImage frame)
        {
            pixels = frame.Crop(Region);
            IsRead = false;
        }
    }
}
