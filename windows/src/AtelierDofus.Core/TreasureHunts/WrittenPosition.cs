using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.TreasureHunts;

public static class WrittenPosition
{
    private static readonly double[] InkLevels = [0.5, 0.6, 0.7];
    private const int LeastContrast = 60;
    private const char Digit = '0';

    public static MapPosition? Read(string text, PixelImage frame, PixelRect area)
    {
        var written = string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
        if (InkLevels.Select(level => ShapesIn(frame, area, level)).FirstOrDefault(seen => seen?.Length == written.Length) is not { } shapes) return null;
        var characters = new char[shapes.Length];
        for (var at = 0; at < shapes.Length; at++)
        {
            var read = shapes[at] switch
            {
                Digit => DigitFrom(written[at]),
                ',' => written[at] is ',' or '.' or ';' ? ',' : null,
                '-' => written[at] is '-' or '–' or '—' ? '-' : null,
                var bracket => (char?)bracket,
            };
            if (read is not { } known) return null;
            characters[at] = known;
        }
        var numbers = new string(characters[1..^1]).Split(',');
        return numbers.Length == 2 && int.TryParse(numbers[0], out var x) && int.TryParse(numbers[1], out var y) ? new(x, y) : null;
    }

    private static string? ShapesIn(PixelImage frame, PixelRect area, double inkLevel)
    {
        var pixels = new PanelPixels(frame, area);
        if (pixels.Area.IsEmpty || pixels.Brightest - pixels.Background < LeastContrast) return null;
        var threshold = pixels.Background + (pixels.Brightest - pixels.Background) * inkLevel;
        bool IsInk(int x, int y) => pixels.LightAt(x, y) > threshold;
        var glyphs = PanelPixels.Runs(pixels.Area.Width, x => Enumerable.Range(0, pixels.Area.Height).Any(y => IsInk(x, y))).Select(run =>
        {
            var rows = Enumerable.Range(0, pixels.Area.Height).Where(y => Enumerable.Range(run.Start, run.End - run.Start).Any(x => IsInk(x, y))).ToList();
            return new PixelRect(run.Start, rows[0], run.End - run.Start, rows[^1] + 1 - rows[0]);
        }).ToList();
        if (glyphs.Count < 5) return null;
        var opening = glyphs[0];
        return IsBracket(opening, opening) && IsBracket(glyphs[^1], opening) && glyphs[1..^1].Select(glyph => ShapeOf(glyph, opening)).ToList() is var inside && inside.TrueForAll(shape => shape is not null)
            ? $"[{string.Concat(inside)}]"
            : null;
    }

    private static bool IsBracket(PixelRect glyph, PixelRect opening) =>
        glyph.Width <= opening.Height * 0.5 && Math.Abs(glyph.Y - opening.Y) <= opening.Height * 0.1 + 0.5 && Math.Abs(glyph.Bottom - opening.Bottom) <= opening.Height * 0.1 + 0.5;

    private static char? ShapeOf(PixelRect glyph, PixelRect bracket)
    {
        var (top, bottom, height) = ((glyph.Y - bracket.Y) / (double)bracket.Height, (glyph.Bottom - bracket.Y) / (double)bracket.Height, glyph.Height / (double)bracket.Height);
        if (height is >= 0.55 and <= 0.92 && bottom < 0.96 && glyph.Width <= bracket.Height * 0.85) return Digit;
        if (height > 0.45) return null;
        if (top >= 0.55 && bottom >= 0.85) return ',';
        return top >= 0.35 && bottom <= 0.8 && glyph.Width >= glyph.Height ? '-' : null;
    }

    private static char? DigitFrom(char read) => read switch
    {
        >= '0' and <= '9' => read,
        'O' or 'o' => '0',
        'I' or 'l' or '|' => '1',
        'Z' => '2',
        'G' => '6',
        'B' => '8',
        _ => null,
    };
}
