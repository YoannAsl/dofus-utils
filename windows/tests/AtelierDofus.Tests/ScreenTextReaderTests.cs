using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Tests;

public class ScreenTextReaderTests
{
    private readonly RecordingRecognizer recognizer = new();

    [Fact]
    public async Task ManyReadsOfDifferentAreasReuseTheSameFewBuffers()
    {
        var reader = new UpscalingTextReader(recognizer);
        var frame = Noise(1280, 720);
        var random = new Random(1);

        for (var read = 0; read < 200; read++)
        {
            await reader.ReadAsync(frame, AnyArea(random, 1200, 700), 1);
            await reader.ReadAsync(frame, AnyArea(random, 400, 400), 2);
        }

        Assert.InRange(recognizer.Buffers.Count, 1, 4);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ASmallAreaReadAfterALargeOneShowsOnlyItsOwnPixels(int upscale)
    {
        var frame = Noise(400, 300);
        var small = new PixelRect(37, 21, 90, 60);
        var fresh = new UpscalingTextReader(recognizer);
        var used = new UpscalingTextReader(recognizer);

        await fresh.ReadAsync(frame, small, upscale);
        var expected = recognizer.LastPixels;
        await used.ReadAsync(frame, new(5, 5, 380, 280), upscale);
        await used.ReadAsync(frame, small, upscale);

        Assert.Equal(expected, recognizer.LastPixels);
    }

    [Fact]
    public async Task ReadingWorksAgainAfterItsBuffersWereReleased()
    {
        var reader = new UpscalingTextReader(recognizer);
        var frame = Noise(400, 300);
        await reader.ReadAsync(frame, new(37, 21, 90, 60), 2);
        var expected = recognizer.LastPixels;

        reader.ReleaseBuffers();
        await reader.ReadAsync(frame, new(37, 21, 90, 60), 2);

        Assert.Equal(expected, recognizer.LastPixels);
        Assert.Equal(2, recognizer.Buffers.Count);
    }

    [Fact]
    public async Task ReadsAskedAtTheSameTimeDoNotMixTheirPixels()
    {
        var reader = new UpscalingTextReader(recognizer);
        var frames = Enumerable.Range(0, 8).Select(shade => Plain(300, 200, (byte)(shade * 30))).ToList();

        await Task.WhenAll(frames.Select(frame => reader.ReadAsync(frame, new(10, 10, 200, 150), 2)));

        Assert.All(recognizer.Seen, pixels => Assert.Single(pixels.Where((_, index) => index % PixelImage.BytesPerPixel == 0).Distinct()));
        Assert.Equal(8, recognizer.Seen.Select(pixels => pixels[0]).Distinct().Count());
    }

    private static PixelRect AnyArea(Random random, int widest, int tallest) => new(random.Next(80), random.Next(20), random.Next(100, widest), random.Next(100, tallest));

    private static PixelImage Noise(int width, int height)
    {
        var image = new PixelImage(width, height);
        new Random(3).NextBytes(image.Bgra);
        for (var alpha = 3; alpha < image.Bgra.Length; alpha += PixelImage.BytesPerPixel) image.Bgra[alpha] = 255;
        return image;
    }

    private static PixelImage Plain(int width, int height, byte shade)
    {
        var image = new PixelImage(width, height);
        Array.Fill(image.Bgra, shade);
        return image;
    }

    private sealed class RecordingRecognizer : ITextRecognizer
    {
        public int LongestSide => 10_000;
        public HashSet<byte[]> Buffers { get; } = [];
        public List<byte[]> Seen { get; } = [];
        public byte[] LastPixels => Seen[^1];

        public async Task<OcrDocument> RecognizeAsync(PixelImage image, CancellationToken cancellation = default)
        {
            Buffers.Add(image.Bgra);
            await Task.Yield();
            if (image.ByteCount < 2_000_000) Seen.Add(image.Bgra[..image.ByteCount]);
            return OcrDocument.Empty;
        }
    }
}
