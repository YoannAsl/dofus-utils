using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Smithmagic;

public enum ForgeSight
{
    NoForge,
    Unchanged,
    Read,
}

public sealed class ForgeWatcher(IScreenTextReader reader)
{
    private const int ReadingWidth = 6000;
    private const int LargestUpscale = 3;

    private readonly RuneStockReader stockReader = new();
    private PixelRect? region;
    private StockTable? stocks;
    private Thumbnail? lastLook;
    private ForgeReading? lastReading;

    public async Task<(ForgeSight Sight, ForgeReading? Reading)> ObserveAsync(PixelImage frame, CancellationToken cancellation = default)
    {
        var upscale = (int)Math.Clamp(Math.Round((double)ReadingWidth / frame.Width), 1, LargestUpscale);
        if (region is { } known && known.Right <= frame.Width && known.Bottom <= frame.Height && await ReadRegionAsync(frame, known, upscale, cancellation).ConfigureAwait(false) is { } seen) return seen;

        Forget();
        var window = ForgeWindow.Find(await reader.ReadAsync(frame, frame.Bounds, upscale, cancellation).ConfigureAwait(false));
        if (window?.RegionIn(frame.Bounds) is not { } found || window.Stocks is not { } table) return (ForgeSight.NoForge, null);
        region = found;
        stocks = table;
        return await ReadRegionAsync(frame, found, upscale, cancellation).ConfigureAwait(false) ?? (ForgeSight.NoForge, null);
    }

    private async Task<(ForgeSight, ForgeReading?)?> ReadRegionAsync(PixelImage frame, PixelRect area, int upscale, CancellationToken cancellation)
    {
        var table = stocks!;
        var watched = PixelRect.FromEdges(area.X, area.Y, Math.Min(frame.Width, (int)Math.Round(table.ModifX + RuneStockReader.TableRight * table.Span)), area.Bottom);
        var look = Thumbnail.Of(frame, watched);
        if (lastLook is not null && !look.IsVisiblyDifferentFrom(lastLook))
        {
            if (lastReading is not { IsSettled: false } moving) return (ForgeSight.Unchanged, null);
            return (ForgeSight.Read, lastReading = moving with { IsSettled = true });
        }

        if (ForgeWindow.Find(await reader.ReadAsync(frame, area, upscale, cancellation).ConfigureAwait(false)) is not { } window)
        {
            Forget();
            return null;
        }
        var pixels = frame.Crop(watched);
        var moved = window.MinX - table.MinX;
        var reading = window.Read(centers => stockReader.Read(pixels, table.Offset(-area.X) with { ModifX = table.ModifX - area.X + moved }, [.. centers.Select(center => center - area.Y)]));
        lastLook = look;
        if (reading == lastReading) return (ForgeSight.Unchanged, null);
        return (ForgeSight.Read, lastReading = reading);
    }

    private void Forget()
    {
        region = null;
        lastLook = null;
        lastReading = null;
    }

    private sealed class Thumbnail
    {
        private const int VisibleChange = 40;
        private const int FewestChangedPixels = 4;

        private readonly int width;
        private readonly byte[] levels;

        private Thumbnail(int width, byte[] levels)
        {
            this.width = width;
            this.levels = levels;
        }

        public static Thumbnail Of(PixelImage frame, PixelRect area)
        {
            var (width, height) = (area.Width / 2, area.Height / 2);
            var levels = new byte[width * height];
            for (var y = 0; y < height; y++)
            {
                var above = frame.Bgra.AsSpan((area.Y + 2 * y) * frame.Stride + area.X * PixelImage.BytesPerPixel, width * 8);
                var below = frame.Bgra.AsSpan((area.Y + 2 * y + 1) * frame.Stride + area.X * PixelImage.BytesPerPixel, width * 8);
                for (var x = 0; x < width; x++)
                {
                    var pixel = x * 8;
                    var blue = above[pixel] + above[pixel + 4] + below[pixel] + below[pixel + 4];
                    var green = above[pixel + 1] + above[pixel + 5] + below[pixel + 1] + below[pixel + 5];
                    var red = above[pixel + 2] + above[pixel + 6] + below[pixel + 2] + below[pixel + 6];
                    levels[y * width + x] = (byte)(PixelImage.Luminance(red, green, blue) / 4);
                }
            }
            return new(width, levels);
        }

        public bool IsVisiblyDifferentFrom(Thumbnail other)
        {
            if (width != other.width || levels.Length != other.levels.Length) return true;
            var changed = 0;
            for (var index = 0; index < levels.Length; index++)
            {
                if (Math.Abs(levels[index] - other.levels[index]) > VisibleChange && ++changed >= FewestChangedPixels) return true;
            }
            return false;
        }
    }
}
