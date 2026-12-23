using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace AtelierDofus.Core.Imaging;

public sealed class LanczosUpscaler
{
    private const int Lobes = 3;
    private const int FixedPointBits = 22;
    private const int Half = 1 << (FixedPointBits - 1);
    private const uint Opaque = 0xFF000000;

    private readonly ReusableImage widenedPixels = new();
    private readonly ReusableImage resultPixels = new();

    private readonly record struct Kernel(int FirstSample, int[] Weights);

    public PixelImage Upscale(PixelImage source, int factor)
    {
        if (factor <= 1) return source;
        var widened = widenedPixels.Resize(source.Width * factor, source.Height);
        var columns = Kernels(source.Width, factor);
        Parallel.For(0, source.Height, y => WidenRow(source, widened, columns, y));

        var result = resultPixels.Resize(widened.Width, source.Height * factor);
        var rows = Kernels(source.Height, factor);
        Parallel.For(0, result.Height, y => BlendRows(widened, result, rows[y], y));
        return result;
    }

    public void Release()
    {
        widenedPixels.Release();
        resultPixels.Release();
    }

    private static void WidenRow(PixelImage source, PixelImage target, Kernel[] columns, int y)
    {
        var input = source.Row(y);
        var output = MemoryMarshal.Cast<byte, uint>(target.Bgra.AsSpan(y * target.Stride, target.Stride));
        for (var x = 0; x < columns.Length; x++)
        {
            var (first, weights) = columns[x];
            var samples = input.Slice(first, weights.Length);
            var sum = Vector128.Create(Half);
            for (var k = 0; k < samples.Length; k++) sum += ChannelsOf(samples[k]) * weights[k];
            var channels = Vector128.Narrow(ToByteRange(sum), Vector128<int>.Zero).AsUInt16();
            output[x] = Vector128.Narrow(channels, channels).AsUInt32().ToScalar() | Opaque;
        }
    }

    private static void BlendRows(PixelImage source, PixelImage target, Kernel kernel, int y)
    {
        var output = target.Bgra.AsSpan(y * target.Stride, target.Stride);
        var (first, weights) = kernel;
        var input = source.Bgra.AsSpan(first * source.Stride, weights.Length * source.Stride);
        var i = 0;
        for (; i <= output.Length - Vector128<byte>.Count; i += Vector128<byte>.Count)
        {
            var (low, high) = (Vector256.Create(Half), Vector256.Create(Half));
            for (var k = 0; k < weights.Length; k++)
            {
                var (lowSamples, highSamples) = Vector256.Widen(Vector256.WidenLower(Vector128.Create(input.Slice(k * source.Stride + i, Vector128<byte>.Count)).ToVector256Unsafe()));
                low += lowSamples.AsInt32() * weights[k];
                high += highSamples.AsInt32() * weights[k];
            }
            var blended = Vector256.Narrow(ToByteRange(low), ToByteRange(high)).AsUInt16();
            Vector128.Narrow(blended.GetLower(), blended.GetUpper()).CopyTo(output[i..]);
        }
        for (; i < output.Length; i++)
        {
            var sum = Half;
            for (var k = 0; k < weights.Length; k++) sum += input[k * source.Stride + i] * weights[k];
            output[i] = (byte)Math.Clamp(sum >> FixedPointBits, 0, 255);
        }
    }

    private static Vector128<int> ChannelsOf(uint pixel) => Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalarUnsafe(pixel).AsByte())).AsInt32();

    private static Vector128<int> ToByteRange(Vector128<int> sum) => Vector128.Min(Vector128.Max(sum >> FixedPointBits, Vector128<int>.Zero), Vector128.Create(255));

    private static Vector256<int> ToByteRange(Vector256<int> sum) => Vector256.Min(Vector256.Max(sum >> FixedPointBits, Vector256<int>.Zero), Vector256.Create(255));

    private static Kernel[] Kernels(int sourceLength, int factor)
    {
        var kernels = new Kernel[sourceLength * factor];
        for (var i = 0; i < kernels.Length; i++)
        {
            var center = (i + 0.5) / factor;
            var first = Math.Max(0, (int)(center - Lobes + 0.5));
            var end = Math.Min(sourceLength, (int)(center + Lobes + 0.5));
            var weights = Enumerable.Range(first, end - first).Select(sample => Lanczos(sample - center + 0.5)).ToArray();
            var total = weights.Sum();
            kernels[i] = WithoutOuterZeros(first, Array.ConvertAll(weights, weight => (int)Math.Round(weight / total * (1 << FixedPointBits), MidpointRounding.AwayFromZero)));
        }
        return kernels;
    }

    private static Kernel WithoutOuterZeros(int first, int[] weights)
    {
        var start = Array.FindIndex(weights, weight => weight != 0);
        return new(first + start, weights[start..(Array.FindLastIndex(weights, weight => weight != 0) + 1)]);
    }

    private static double Lanczos(double x) => Math.Abs(x) < Lobes ? Sinc(x) * Sinc(x / Lobes) : 0;

    private static double Sinc(double x) => x == 0 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);
}
