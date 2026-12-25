using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Inventories;

internal static class PixelSampler
{
    public const int Channels = 3;
    private const double KernelReach = 2;

    public static float[] Sample(PixelImage image, double left, double top, double width, double height, int newWidth, int newHeight)
    {
        var columns = Kernels(left, width, newWidth, image.Width);
        var rows = Kernels(top, height, newHeight, image.Height);
        var firstRow = rows.Min(row => row.First);
        var lastRow = rows.Max(row => row.First + row.Weights.Length);
        var narrowed = new float[(lastRow - firstRow) * newWidth * Channels];
        for (var y = firstRow; y < lastRow; y++)
        {
            for (var x = 0; x < newWidth; x++)
            {
                var (first, weights) = columns[x];
                for (var channel = 0; channel < Channels; channel++)
                {
                    var sum = 0f;
                    for (var k = 0; k < weights.Length; k++) sum += weights[k] * image.Bgra[y * image.Stride + (first + k) * PixelImage.BytesPerPixel + channel];
                    narrowed[((y - firstRow) * newWidth + x) * Channels + channel] = sum;
                }
            }
        }
        var result = new float[newWidth * newHeight * Channels];
        var rowLength = newWidth * Channels;
        for (var y = 0; y < newHeight; y++)
        {
            var (first, weights) = rows[y];
            for (var index = 0; index < rowLength; index++)
            {
                var sum = 0f;
                for (var k = 0; k < weights.Length; k++) sum += weights[k] * narrowed[(first - firstRow + k) * rowLength + index];
                result[y * rowLength + index] = Math.Clamp(sum, 0, 255);
            }
        }
        return result;
    }

    private static (int First, float[] Weights)[] Kernels(double start, double length, int newLength, int limit)
    {
        var scale = length / newLength;
        var stretch = Math.Max(scale, 1);
        return [.. Enumerable.Range(0, newLength).Select(index =>
        {
            var center = start + (index + 0.5) * scale - 0.5;
            var first = Math.Clamp((int)Math.Ceiling(center - KernelReach * stretch), 0, limit - 1);
            var last = Math.Clamp((int)Math.Floor(center + KernelReach * stretch), first, limit - 1);
            var weights = Enumerable.Range(first, last - first + 1).Select(sample => Cubic((sample - center) / stretch)).ToArray();
            var total = weights.Sum();
            return (first, Array.ConvertAll(weights, weight => (float)(total == 0 ? 1.0 / weights.Length : weight / total)));
        })];
    }

    private static double Cubic(double x)
    {
        x = Math.Abs(x);
        if (x < 1) return (1.5 * x - 2.5) * x * x + 1;
        return x < 2 ? ((-0.5 * x + 2.5) * x - 4) * x + 2 : 0;
    }
}
