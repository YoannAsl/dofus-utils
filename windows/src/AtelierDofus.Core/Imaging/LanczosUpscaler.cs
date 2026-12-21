namespace AtelierDofus.Core.Imaging;

public sealed class LanczosUpscaler
{
    private const int Lobes = 3;
    private const int FixedPointBits = 22;
    private const int Half = 1 << (FixedPointBits - 1);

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
        var input = source.Bgra.AsSpan(y * source.Stride, source.Stride);
        var output = target.Bgra.AsSpan(y * target.Stride, target.Stride);
        for (var x = 0; x < columns.Length; x++)
        {
            var (first, weights) = columns[x];
            int blue = Half, green = Half, red = Half;
            for (var k = 0; k < weights.Length; k++)
            {
                var sample = (first + k) * PixelImage.BytesPerPixel;
                blue += input[sample] * weights[k];
                green += input[sample + 1] * weights[k];
                red += input[sample + 2] * weights[k];
            }
            var pixel = x * PixelImage.BytesPerPixel;
            output[pixel] = ToByte(blue);
            output[pixel + 1] = ToByte(green);
            output[pixel + 2] = ToByte(red);
            output[pixel + 3] = 255;
        }
    }

    private static void BlendRows(PixelImage source, PixelImage target, Kernel kernel, int y)
    {
        var output = target.Bgra.AsSpan(y * target.Stride, target.Stride);
        var (first, weights) = kernel;
        for (var i = 0; i < output.Length; i++)
        {
            var sum = Half;
            for (var k = 0; k < weights.Length; k++) sum += source.Bgra[(first + k) * source.Stride + i] * weights[k];
            output[i] = ToByte(sum);
        }
    }

    private static byte ToByte(int fixedPoint) => (byte)Math.Clamp(fixedPoint >> FixedPointBits, 0, 255);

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
            kernels[i] = new(first, Array.ConvertAll(weights, weight => (int)Math.Round(weight / total * (1 << FixedPointBits), MidpointRounding.AwayFromZero)));
        }
        return kernels;
    }

    private static double Lanczos(double x) => Math.Abs(x) < Lobes ? Sinc(x) * Sinc(x / Lobes) : 0;

    private static double Sinc(double x) => x == 0 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);
}
