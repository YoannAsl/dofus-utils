using System.Numerics;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Inventories;

public sealed class CellPicture
{
    public const int Side = 63;
    internal const int Channels = PixelSampler.Channels;
    public const int ByteCount = Side * Side * Channels;

    internal const int Border = 4;
    private const int QuantityHeight = 22;
    private const int QuantityWidth = 34;
    private const int LongQuantityWidth = 46;
    private const int BlockSize = 4;
    private const int Blocks = (Side - 2 * Border) / BlockSize;
    private const double LargestIconDifference = 0.14;
    private const double LargestRoughDifference = 0.25;
    private const double HopelessDifference = 0.35;
    private const double LeastIconPresence = 6;

    private static readonly int[] Shifts = [0, -1, 1];

    private readonly Lazy<float[]> signature;
    private readonly WeakReference<float[]?> outline = new(null);

    public CellPicture(byte[] pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, ByteCount);
        Pixels = pixels;
        signature = new(Summarize);
    }

    public byte[] Pixels { get; }

    internal float[] Outline
    {
        get
        {
            if (outline.TryGetTarget(out var kept)) return kept;
            var fresh = Blur(WithoutBackground());
            outline.SetTarget(fresh);
            return fresh;
        }
    }

    public bool IsEmpty => signature.Value.Max(Math.Abs) < LeastIconPresence;

    public static CellPicture From(PixelImage frame, PixelRect cell) =>
        new(Array.ConvertAll(PixelSampler.Sample(frame, cell.X, cell.Y, cell.Width, cell.Height, Side, Side), level => (byte)Math.Round(level)));

    public bool ShowsSameIconAs(CellPicture other) => IsEmpty || other.IsEmpty ? IsEmpty && other.IsEmpty : RoughDifferenceFrom(other) <= LargestRoughDifference && DifferenceFrom(other, LargestIconDifference) <= LargestIconDifference;

    public double RoughDifferenceFrom(CellPicture other)
    {
        var (difference, total) = Compare(signature.Value, other.signature.Value);
        return difference / (total + 1);
    }

    public double DifferenceFrom(CellPicture other) => DifferenceFrom(other, 0);

    private double DifferenceFrom(CellPicture other, double enough)
    {
        var (mine, theirs) = (Outline, other.Outline);
        var least = double.PositiveInfinity;
        foreach (var down in Shifts)
        {
            foreach (var across in Shifts)
            {
                var shift = (down * Side + across) * PixelSampler.Channels;
                var (difference, total) = (0.0, 1.0);
                for (var y = Border + 1; y < Side - Border - 1; y++)
                {
                    var start = (y * Side + (y < QuantityHeight + 1 ? LongQuantityWidth : Border) + 1) * PixelSampler.Channels;
                    var length = (y * Side + Side - Border - 1) * PixelSampler.Channels - start;
                    var (rowDifference, rowTotal) = Compare(mine.AsSpan(start, length), theirs.AsSpan(start + shift, length));
                    difference += rowDifference;
                    total += rowTotal;
                }
                least = Math.Min(least, difference / total);
                if (least <= enough || enough > 0 && least > HopelessDifference) return least;
            }
        }
        return least;
    }

    private static (float Difference, float Total) Compare(ReadOnlySpan<float> mine, ReadOnlySpan<float> theirs)
    {
        var (differences, totals) = (Vector<float>.Zero, Vector<float>.Zero);
        var index = 0;
        for (; index <= mine.Length - Vector<float>.Count; index += Vector<float>.Count)
        {
            var (left, right) = (new Vector<float>(mine[index..]), new Vector<float>(theirs[index..]));
            differences += Vector.Abs(left - right);
            totals += Vector.Abs(left) + Vector.Abs(right);
        }
        var (difference, total) = (Vector.Sum(differences), Vector.Sum(totals));
        for (; index < mine.Length; index++)
        {
            difference += Math.Abs(mine[index] - theirs[index]);
            total += Math.Abs(mine[index]) + Math.Abs(theirs[index]);
        }
        return (difference, total);
    }

    public PixelImage ToImage()
    {
        var image = new PixelImage(Side, Side);
        for (var pixel = 0; pixel < Side * Side; pixel++)
        {
            Pixels.AsSpan(pixel * PixelSampler.Channels, PixelSampler.Channels).CopyTo(image.Bgra.AsSpan(pixel * PixelImage.BytesPerPixel));
            image.Bgra[pixel * PixelImage.BytesPerPixel + PixelSampler.Channels] = 255;
        }
        return image;
    }

    internal static bool IsIconArea(int x, int y) => x is >= Border and < Side - Border && y is >= Border and < Side - Border && !(y < QuantityHeight && x < QuantityWidth);

    internal static bool MayHoldQuantity(int x, int y) => y <= QuantityHeight && x <= LongQuantityWidth;

    internal static float[] Blur(float[] pixels) => BlurAlong(BlurAlong(pixels, PixelSampler.Channels), Side * PixelSampler.Channels);

    private static float[] BlurAlong(float[] pixels, int step)
    {
        var result = new float[pixels.Length];
        for (var y = Border; y < Side - Border; y++)
        {
            for (var x = Border; x < Side - Border; x++)
            {
                if (!IsIconArea(x, y)) continue;
                var pixel = (y * Side + x) * PixelSampler.Channels;
                for (var index = pixel; index < pixel + PixelSampler.Channels; index++) result[index] = (pixels[index - step] + 2 * pixels[index] + pixels[index + step]) / 4;
            }
        }
        return result;
    }

    private float[] WithoutBackground()
    {
        var background = new float[PixelSampler.Channels];
        for (var channel = 0; channel < background.Length; channel++)
        {
            var ring = new List<byte>();
            for (var place = Border; place < Side - Border; place++)
            {
                ring.Add(Pixels[((Side - Border) * Side + place) * PixelSampler.Channels + channel]);
                ring.Add(Pixels[(place * Side + Side - Border) * PixelSampler.Channels + channel]);
                ring.Add(Pixels[(place * Side + Border - 1) * PixelSampler.Channels + channel]);
            }
            ring.Sort();
            background[channel] = ring[ring.Count / 2];
        }
        var result = new float[ByteCount];
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                if (!IsIconArea(x, y)) continue;
                for (var channel = 0; channel < background.Length; channel++)
                {
                    var index = (y * Side + x) * PixelSampler.Channels + channel;
                    result[index] = Pixels[index] - background[channel];
                }
            }
        }
        return result;
    }

    private float[] Summarize()
    {
        var icon = WithoutBackground();
        var sums = new float[Blocks * Blocks * PixelSampler.Channels];
        for (var y = 0; y < Blocks * BlockSize; y++)
        {
            for (var x = 0; x < Blocks * BlockSize; x++)
            {
                if (y + Border < QuantityHeight && x + Border < LongQuantityWidth) continue;
                for (var channel = 0; channel < PixelSampler.Channels; channel++)
                {
                    sums[(y / BlockSize * Blocks + x / BlockSize) * PixelSampler.Channels + channel] += icon[((y + Border) * Side + x + Border) * PixelSampler.Channels + channel] / (BlockSize * BlockSize);
                }
            }
        }
        return sums;
    }
}
