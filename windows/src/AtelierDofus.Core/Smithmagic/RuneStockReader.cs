using System.Globalization;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Smithmagic;

public sealed record StockTable(double MinX, double ModifX, double Span)
{
    public StockTable Offset(double x) => this with { MinX = MinX + x, ModifX = ModifX + x };
}

public sealed class RuneStockReader
{
    public const double TableRight = 0.64;

    private const int ReadDigitHeight = 36;
    private const int LargestUpscale = 5;
    private const int WhiteLevel = 170;
    private const double FarthestGlyph = 0.3;
    private const double LeastGlyphLead = 0.03;
    private const double FarthestWornGlyph = 0.4;
    private const double LeastWornGlyphLead = 0.08;
    private const int FlatCellContrast = 60;
    private const int LeastOpaqueContrast = 215;

    private const double DigitHeight = 0.0245;
    private const double CellLeft = -0.015;
    private const double CellRight = 0.074;
    private const double CellHalfHeight = 0.035;
    private const double ColumnPitch = 0.1215;
    private const double ColumnTolerance = 0.012;
    private const double LargestTableShift = 0.04;
    private const double LargestDigitGap = 0.018;
    private const double LargestStartOffset = 0.015;
    private const double NextColumnReach = 0.0175;

    private static readonly double[] FirstDigitX = [0.272, 0.394, 0.515];

    private readonly LanczosUpscaler upscaler = new();

    public IReadOnlyList<IReadOnlyList<int?>> Read(PixelImage image, StockTable table, IReadOnlyList<double> rowCenters)
    {
        if (IsFaded(image, table, rowCenters)) return [.. rowCenters.Select(_ => (IReadOnlyList<int?>)[.. FirstDigitX.Select(_ => (int?)null)])];
        var aligned = AlignToDigits(image, table, rowCenters);
        return [.. rowCenters.Select(center => (IReadOnlyList<int?>)[.. FirstDigitX.Select(column => ReadCell(image, aligned, column, center))])];
    }

    private static bool IsFaded(PixelImage image, StockTable table, IReadOnlyList<double> rowCenters)
    {
        if (rowCenters.Count == 0) return false;
        var (left, right) = (Math.Max(0, Pixel(table.ModifX + (FirstDigitX[0] + CellLeft) * table.Span)), Math.Min(image.Width, Pixel(table.ModifX + TableRight * table.Span)));
        var (top, bottom) = (Math.Max(0, Pixel(rowCenters.Min() - CellHalfHeight * table.Span)), Math.Min(image.Height, Pixel(rowCenters.Max() + CellHalfHeight * table.Span)));
        var (darkest, brightest) = (255, 0);
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var pixel = y * image.Stride + x * PixelImage.BytesPerPixel;
                var level = Math.Min(image.Bgra[pixel], Math.Min(image.Bgra[pixel + 1], image.Bgra[pixel + 2]));
                (darkest, brightest) = (Math.Min(darkest, level), Math.Max(brightest, level));
            }
        }
        return brightest - darkest < LeastOpaqueContrast;
    }

    private static int UpscaleFor(double span) => (int)Math.Clamp(Math.Round(ReadDigitHeight / (DigitHeight * span)), 1, LargestUpscale);

    private static int Pixel(double position) => (int)Math.Round(position);

    private StockTable AlignToDigits(PixelImage image, StockTable table, IReadOnlyList<double> rowCenters)
    {
        var span = table.Span;
        var digitX = table.ModifX + FirstDigitX[0] * span;
        var factor = UpscaleFor(span);
        var shifts = new List<double>();
        foreach (var center in rowCenters)
        {
            var (top, bottom) = (center - CellHalfHeight * span, center + CellHalfHeight * span);
            var (left, right) = (Pixel(digitX - 1.5 * LargestTableShift * span), Pixel(digitX + CellRight * span));
            if (top < 0 || bottom > image.Height || left < 0 || right > image.Width) continue;
            var digits = DigitsOnLine(image, PixelRect.FromEdges(left, Pixel(top), right, Pixel(bottom)), factor, span);
            if (digits.Count > 0) shifts.Add(left + (double)digits[0].Left / factor - digitX);
        }
        if (shifts.Count == 0) return table;
        shifts.Sort();
        var shift = (shifts[(shifts.Count - 1) / 2] + shifts[shifts.Count / 2]) / 2;
        return Math.Abs(shift) > LargestTableShift * span ? table : table with { ModifX = table.ModifX + shift };
    }

    private int? ReadCell(PixelImage image, StockTable table, double column, double center)
    {
        var span = table.Span;
        var digitX = table.ModifX + column * span;
        var (top, bottom) = (center - CellHalfHeight * span, center + CellHalfHeight * span);
        if (top < 0 || bottom > image.Height || digitX + CellRight * span > image.Width) return null;

        var left = Pixel(digitX - ColumnTolerance * span);
        var right = Math.Min(image.Width, Pixel(table.ModifX + TableRight * span));
        var factor = UpscaleFor(span);
        var nextColumn = (digitX + (ColumnPitch - NextColumnReach) * span - left) * factor;
        var digits = DigitsOnLine(image, PixelRect.FromEdges(left, Pixel(top), right, Pixel(bottom)), factor, span).Where(digit => digit.Left < nextColumn).ToList();
        if (digits.Count > 0)
        {
            var startsLate = left + (double)digits[0].Left / factor - digitX > LargestStartOffset * span;
            return startsLate ? null : Classify(digits, LargestDigitGap * span * factor);
        }
        return IsFlat(image.Crop(PixelRect.FromEdges(Pixel(digitX + CellLeft * span), Pixel(top), Pixel(digitX + CellRight * span), Pixel(bottom)))) ? 0 : 1;
    }

    private static bool IsFlat(PixelImage cell)
    {
        var (darkest, brightest) = (255, 0);
        for (var index = 0; index < cell.ByteCount; index += PixelImage.BytesPerPixel)
        {
            var level = PixelImage.Luminance(cell.Bgra[index + 2], cell.Bgra[index + 1], cell.Bgra[index]);
            (darkest, brightest) = (Math.Min(darkest, level), Math.Max(brightest, level));
        }
        return brightest - darkest < FlatCellContrast;
    }

    private List<Blob> DigitsOnLine(PixelImage image, PixelRect line, int factor, double span)
    {
        var expected = DigitHeight * span * factor;
        var digits = JoinSplitDigits(WhiteBlobs(upscaler.Upscale(image.Crop(line), factor)), expected)
            .Where(blob => blob.Height > 0.75 * expected && blob.Height < 1.35 * expected && blob.Width > 0.3 * expected)
            .OrderBy(blob => blob.Left)
            .ToList();
        return digits.FindAll(blob => Math.Abs(blob.Top - digits[0].Top) < 0.25 * expected);
    }

    private static List<Blob> WhiteBlobs(PixelImage image)
    {
        var isWhite = new bool[image.Width * image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 1; x < image.Width - 1; x++)
            {
                var pixel = y * image.Stride + x * PixelImage.BytesPerPixel;
                isWhite[y * image.Width + x] = image.Bgra[pixel] >= WhiteLevel && image.Bgra[pixel + 1] >= WhiteLevel && image.Bgra[pixel + 2] >= WhiteLevel;
            }
        }

        var blobs = new List<Blob>();
        var pending = new Stack<int>();
        for (var start = 0; start < isWhite.Length; start++)
        {
            if (!isWhite[start]) continue;
            var pixels = new List<(int X, int Y)>();
            isWhite[start] = false;
            pending.Push(start);
            while (pending.TryPop(out var index))
            {
                pixels.Add((index % image.Width, index / image.Width));
                foreach (var row in new[] { index - image.Width, index, index + image.Width })
                {
                    for (var neighbour = row - 1; neighbour <= row + 1; neighbour++)
                    {
                        if (neighbour < 0 || neighbour >= isWhite.Length || !isWhite[neighbour]) continue;
                        isWhite[neighbour] = false;
                        pending.Push(neighbour);
                    }
                }
            }
            blobs.Add(new(pixels));
        }
        return blobs;
    }

    private static List<Blob> JoinSplitDigits(List<Blob> blobs, double expected)
    {
        var whole = blobs.FindAll(blob => blob.Height > 0.75 * expected);
        var pieces = blobs.Where(blob => blob.Height <= 0.75 * expected).OrderBy(blob => blob.Top).ToList();
        while (pieces.Count > 0)
        {
            var piece = pieces[0];
            pieces.RemoveAt(0);
            var other = pieces.FindIndex(blob => piece.IsAbove(blob) && piece.HeightWith(blob) < 1.2 * expected);
            if (other < 0) continue;
            var joined = new Blob([.. piece.Pixels, .. pieces[other].Pixels]);
            pieces.RemoveAt(other);
            if (joined.Height > 0.75 * expected) whole.Add(joined);
            else pieces.Insert(0, joined);
        }
        return whole;
    }

    private static int? Classify(List<Blob> digits, double largestGap)
    {
        if (digits.Zip(digits.Skip(1), (before, after) => after.Left - before.Right).Any(gap => gap > largestGap)) return null;
        var number = "";
        foreach (var blob in digits)
        {
            if (Classify(blob) is not { } digit) return null;
            number += digit;
        }
        return int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var stock) ? stock : null;
    }

    private static string? Classify(Blob blob)
    {
        var levels = BoxResampler.Resize(blob.ToMask(), blob.Width, blob.Height, DigitGlyph.Width, DigitGlyph.Height);
        var scores = DigitGlyph.All.Select(glyph => (Distance: glyph.DistanceFrom(levels, (double)blob.Width / blob.Height), glyph.Digit)).OrderBy(score => score.Distance).ToList();
        var (distance, lead) = (scores[0].Distance, scores[1].Distance - scores[0].Distance);
        var isClear = distance <= FarthestGlyph && lead >= LeastGlyphLead;
        var isWorn = distance <= FarthestWornGlyph && lead >= LeastWornGlyphLead;
        return isClear || isWorn ? scores[0].Digit : null;
    }

    private sealed class Blob
    {
        public Blob(List<(int X, int Y)> pixels)
        {
            Pixels = pixels;
            Left = pixels.Min(pixel => pixel.X);
            Top = pixels.Min(pixel => pixel.Y);
            Right = pixels.Max(pixel => pixel.X) + 1;
            Bottom = pixels.Max(pixel => pixel.Y) + 1;
        }

        public List<(int X, int Y)> Pixels { get; }
        public int Left { get; }
        public int Top { get; }
        public int Right { get; }
        public int Bottom { get; }
        public int Width => Right - Left;
        public int Height => Bottom - Top;

        public bool IsAbove(Blob other) => Math.Min(Right, other.Right) - Math.Max(Left, other.Left) > 0.5 * Math.Min(Width, other.Width);

        public int HeightWith(Blob other) => Math.Max(Bottom, other.Bottom) - Math.Min(Top, other.Top);

        public byte[] ToMask()
        {
            var mask = new byte[Width * Height];
            foreach (var (x, y) in Pixels) mask[(y - Top) * Width + x - Left] = 255;
            return mask;
        }
    }
}
