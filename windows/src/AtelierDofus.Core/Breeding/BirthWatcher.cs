using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Breeding;

public sealed class BirthWatcher(IScreenTextReader reader)
{
    private const int ReadingWidth = 6000;
    private const int LargestUpscale = 3;

    private IReadOnlyList<BirthSighting> cards = [];
    private FrameGlance? lastGlance;
    private int lastId;

    public void LoseSight() => lastGlance = null;

    public async Task<IReadOnlyList<BirthSighting>> ObserveAsync(PixelImage frame, CancellationToken cancellation = default)
    {
        var glance = FrameGlance.Of(frame);
        if (lastGlance?.LooksLike(glance) == true) return [];
        var upscale = (int)Math.Clamp(Math.Round((double)ReadingWidth / frame.Width), 1, LargestUpscale);
        var births = BirthScreen.Read(await reader.ReadAsync(frame, frame.Bounds, upscale, cancellation).ConfigureAwait(false), frame);
        lastGlance = glance;

        var previous = cards;
        if (previous.Count == births.Count && previous.Zip(births).All(pair => pair.First.ShowsSameCardAs(pair.Second)))
        {
            cards = [.. births.Zip(previous, (birth, old) => birth with { Sex = birth.Sex ?? old.Sex, Card = old.Card, Litter = old.Litter })];
            return [.. cards.Where((birth, index) => birth.Sex is not null && previous[index].Sex is null)];
        }
        var litter = ++lastId;
        return cards = [.. births.Select(birth => birth with { Card = ++lastId, Litter = litter })];
    }

    private sealed class FrameGlance(byte[] levels)
    {
        private const int Columns = 96;
        private const int Rows = 54;
        private const int SampledEvery = 2;
        private const double UnchangedDifference = 1.5;

        public static FrameGlance Of(PixelImage frame)
        {
            var sums = new long[Columns * Rows];
            var counts = new int[Columns * Rows];
            for (var y = 0; y < frame.Height; y += SampledEvery)
            {
                var pixels = frame.Row(y);
                var row = y * Rows / frame.Height * Columns;
                for (var x = 0; x < pixels.Length; x += SampledEvery)
                {
                    var pixel = pixels[x];
                    var cell = row + x * Columns / pixels.Length;
                    sums[cell] += PixelImage.Luminance((int)(pixel >> 16 & 0xFF), (int)(pixel >> 8 & 0xFF), (int)(pixel & 0xFF));
                    counts[cell]++;
                }
            }
            return new([.. sums.Zip(counts, (sum, count) => (byte)(sum / Math.Max(1, count)))]);
        }

        private byte[] Levels => levels;

        public bool LooksLike(FrameGlance other) => levels.Zip(other.Levels, (before, after) => Math.Abs(before - after)).Average() < UnchangedDifference;
    }
}
