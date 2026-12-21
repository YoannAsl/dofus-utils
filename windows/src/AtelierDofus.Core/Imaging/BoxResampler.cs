namespace AtelierDofus.Core.Imaging;

public static class BoxResampler
{
    public static byte[] Resize(byte[] levels, int width, int height, int newWidth, int newHeight)
    {
        var columns = Spans(width, newWidth);
        var narrowed = new byte[newWidth * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < newWidth; x++) narrowed[y * newWidth + x] = Average(columns[x], sample => levels[y * width + sample]);
        }
        var rows = Spans(height, newHeight);
        var resized = new byte[newWidth * newHeight];
        for (var y = 0; y < newHeight; y++)
        {
            for (var x = 0; x < newWidth; x++) resized[y * newWidth + x] = Average(rows[y], sample => narrowed[sample * newWidth + x]);
        }
        return resized;
    }

    private static byte Average((int First, int End) span, Func<int, byte> level)
    {
        var sum = 0;
        for (var sample = span.First; sample < span.End; sample++) sum += level(sample);
        return (byte)((double)sum / (span.End - span.First) + 0.5);
    }

    private static (int First, int End)[] Spans(int length, int newLength)
    {
        var scale = (double)length / newLength;
        var stretch = Math.Max(scale, 1);
        var spans = new (int, int)[newLength];
        for (var index = 0; index < newLength; index++)
        {
            var center = (index + 0.5) * scale;
            var first = Math.Max(0, (int)(center - stretch / 2 + 0.5));
            var end = Math.Min(length, (int)(center + stretch / 2 + 0.5));
            while (first < end && !IsInside(first)) first++;
            while (end > first && !IsInside(end - 1)) end--;
            spans[index] = (first, end);

            bool IsInside(int sample) => (sample - center + 0.5) / stretch is > -0.5 and <= 0.5;
        }
        return spans;
    }
}
