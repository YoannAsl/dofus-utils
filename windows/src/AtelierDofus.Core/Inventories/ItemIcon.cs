using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Inventories;

public readonly record struct IconMatch(double Likeness, double TintDifference);

public sealed class ItemIcon
{
    private const int DrawnSide = 55;
    private const int TintPatch = 6;
    private const int LeastTrace = 12;
    private const double LeastLikenessToRefine = 0.55;
    private static readonly double[] Sides = [DrawnSide - 1, DrawnSide, DrawnSide + 1];
    private static readonly double[] Lefts = [3, 3.5, 4, 4.5, 5];
    private static readonly double[] Tops = [2.5, 3, 3.5, 4, 4.5, 5];

    private readonly List<Drawing> drawings;

    public ItemIcon(PixelImage icon)
    {
        var background = new byte[] { 67, 47, 46 };
        var side = Math.Max(icon.Width, icon.Height);
        var canvas = new PixelImage(3 * side, 3 * side);
        for (var y = 0; y < canvas.Height; y++)
        {
            for (var x = 0; x < canvas.Width; x++)
            {
                var (sourceX, sourceY) = (x - side, y - side);
                var isInside = sourceX >= 0 && sourceX < icon.Width && sourceY >= 0 && sourceY < icon.Height;
                for (var channel = 0; channel < background.Length; channel++)
                {
                    double level = background[channel];
                    if (isInside)
                    {
                        var pixel = sourceY * icon.Stride + sourceX * PixelImage.BytesPerPixel;
                        var alpha = icon.Bgra[pixel + PixelSampler.Channels] / 255.0;
                        level = icon.Bgra[pixel + channel] * alpha + level * (1 - alpha);
                    }
                    canvas.Bgra[y * canvas.Stride + x * PixelImage.BytesPerPixel + channel] = (byte)Math.Round(level);
                }
            }
        }
        drawings = [.. from drawn in Sides from left in Lefts from top in Tops select Draw(canvas, side, drawn, left, top, background)];
    }

    public IconMatch Match(CellPicture cell)
    {
        var seen = cell.Outline;
        var middle = drawings[drawings.Count / 2];
        var likeness = middle.LikenessTo(seen);
        if (likeness < LeastLikenessToRefine) return new(likeness, middle.TintDifferenceFrom(seen));
        var best = drawings.Select(drawing => (Drawing: drawing, Likeness: drawing.LikenessTo(seen))).MaxBy(match => match.Likeness);
        return new(best.Likeness, best.Drawing.TintDifferenceFrom(seen));
    }

    private static Drawing Draw(PixelImage canvas, int side, double drawn, double left, double top, byte[] background)
    {
        var scale = side / drawn;
        var pixels = PixelSampler.Sample(canvas, side - left * scale, side - top * scale, CellPicture.Side * scale, CellPicture.Side * scale, CellPicture.Side, CellPicture.Side);
        for (var index = 0; index < pixels.Length; index++)
        {
            var pixel = index / PixelSampler.Channels;
            pixels[index] = CellPicture.IsIconArea(pixel % CellPicture.Side, pixel / CellPicture.Side) ? pixels[index] - background[index % PixelSampler.Channels] : 0;
        }
        return new(CellPicture.Blur(pixels));
    }

    private sealed class Drawing
    {
        private readonly float[] pixels;
        private readonly List<int> shape = [];
        private readonly double energy;

        public Drawing(float[] pixels)
        {
            this.pixels = pixels;
            energy = pixels.Sum(level => (double)level * level);
            for (var index = 0; index < pixels.Length; index += PixelSampler.Channels)
            {
                if (Math.Abs(pixels[index]) + Math.Abs(pixels[index + 1]) + Math.Abs(pixels[index + 2]) > LeastTrace) shape.Add(index);
            }
        }

        public double LikenessTo(float[] seen)
        {
            var (product, seenEnergy) = (0.0, 0.0);
            for (var index = 0; index < pixels.Length; index++)
            {
                product += (double)seen[index] * pixels[index];
                seenEnergy += (double)seen[index] * seen[index];
            }
            return (product / Math.Sqrt(seenEnergy * energy + 1) + DetailLikenessTo(seen)) / 2;
        }

        public double TintDifferenceFrom(float[] seen)
        {
            var largest = 0.0;
            for (var top = CellPicture.Border + 1; top + TintPatch < CellPicture.Side - CellPicture.Border; top += TintPatch / 2)
            {
                for (var left = CellPicture.Border + 1; left + TintPatch < CellPicture.Side - CellPicture.Border; left += TintPatch / 2)
                {
                    if (CellPicture.MayHoldQuantity(left, top)) continue;
                    var (blue, green, red) = (0.0, 0.0, 0.0);
                    for (var y = top; y < top + TintPatch; y++)
                    {
                        for (var index = (y * CellPicture.Side + left) * PixelSampler.Channels; index < (y * CellPicture.Side + left + TintPatch) * PixelSampler.Channels; index += PixelSampler.Channels)
                        {
                            blue += seen[index] - pixels[index];
                            green += seen[index + 1] - pixels[index + 1];
                            red += seen[index + 2] - pixels[index + 2];
                        }
                    }
                    var grey = (blue + green + red) / PixelSampler.Channels;
                    largest = Math.Max(largest, Math.Max(Math.Abs(blue - grey), Math.Max(Math.Abs(green - grey), Math.Abs(red - grey))) / (TintPatch * TintPatch));
                }
            }
            return largest;
        }

        private double DetailLikenessTo(float[] seen)
        {
            var (product, mine, theirs) = (0.0, 0.0, 0.0);
            for (var channel = 0; channel < PixelSampler.Channels; channel++)
            {
                var (sum, seenSum, squares, seenSquares, products) = (0.0, 0.0, 0.0, 0.0, 0.0);
                foreach (var index in shape)
                {
                    double level = pixels[index + channel], seenLevel = seen[index + channel];
                    sum += level;
                    seenSum += seenLevel;
                    squares += level * level;
                    seenSquares += seenLevel * seenLevel;
                    products += level * seenLevel;
                }
                var count = Math.Max(1, shape.Count);
                product += products - sum * seenSum / count;
                mine += squares - sum * sum / count;
                theirs += seenSquares - seenSum * seenSum / count;
            }
            return product / Math.Sqrt(mine * theirs + 1);
        }
    }
}
