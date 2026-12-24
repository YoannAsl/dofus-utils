using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.TreasureHunts;

internal sealed class PanelPixels
{
    private readonly PixelImage frame;

    public PanelPixels(PixelImage frame, PixelRect area)
    {
        this.frame = frame;
        Area = area.Intersect(frame.Bounds);
        if (Area.IsEmpty) return;
        var lights = new int[Area.Area];
        for (var y = 0; y < Area.Height; y++)
        {
            for (var x = 0; x < Area.Width; x++) lights[y * Area.Width + x] = LightAt(x, y);
        }
        Array.Sort(lights);
        Background = lights[lights.Length / 2];
        Brightest = lights[^1];
    }

    public PixelRect Area { get; }

    public int Background { get; }

    public int Brightest { get; }

    public int LightAt(int x, int y)
    {
        var pixel = frame.Row(Area.Y + y)[Area.X + x];
        return PixelImage.Luminance((int)(pixel >> 16 & 0xFF), (int)(pixel >> 8 & 0xFF), (int)(pixel & 0xFF));
    }

    public static IEnumerable<(int Start, int End)> Runs(int length, Func<int, bool> isInk)
    {
        var start = -1;
        for (var at = 0; at <= length; at++)
        {
            var ink = at < length && isInk(at);
            if (ink && start < 0) start = at;
            if (ink || start < 0) continue;
            yield return (start, at);
            start = -1;
        }
    }
}
