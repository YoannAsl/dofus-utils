using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.Capture;

public interface ITextRecognizer
{
    int LongestSide { get; }

    Task<OcrDocument> RecognizeAsync(PixelImage image, CancellationToken cancellation = default);
}

public interface IScreenTextReader
{
    Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default);

    Task<OcrDocument> ReadAsDarkOnLightAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default) => ReadAsync(frame, region, upscale, cancellation);

    void ReleaseBuffers();
}

public sealed class UpscalingTextReader(ITextRecognizer recognizer) : IScreenTextReader
{
    private const int LargestKeptPerFrame = 2;

    private readonly SemaphoreSlim oneReadAtATime = new(1, 1);
    private readonly ReusableImage croppedPixels = new();
    private readonly LanczosUpscaler upscaler = new();

    public Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default) => ReadAsync(frame, region, upscale, asDarkOnLight: false, cancellation);

    public Task<OcrDocument> ReadAsDarkOnLightAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default) => ReadAsync(frame, region, upscale, asDarkOnLight: true, cancellation);

    private async Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, bool asDarkOnLight, CancellationToken cancellation)
    {
        var area = region.Intersect(frame.Bounds);
        if (area.IsEmpty) return OcrDocument.Empty;
        var factor = Math.Max(1, Math.Min(upscale, recognizer.LongestSide / Math.Max(area.Width, area.Height)));
        await oneReadAtATime.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            var enlarged = await Task.Run(() =>
            {
                if (area == frame.Bounds && !asDarkOnLight) return upscaler.Upscale(frame, factor);
                var pixels = frame.Crop(area, croppedPixels);
                if (asDarkOnLight) ShowDarkOnLight(pixels);
                return upscaler.Upscale(pixels, factor);
            }, cancellation).ConfigureAwait(false);
            var document = await recognizer.RecognizeAsync(enlarged, cancellation).ConfigureAwait(false);
            if (enlarged.Bounds.Area > frame.Bounds.Area * LargestKeptPerFrame) upscaler.Release();
            return document.ToSource(factor, area.X, area.Y);
        }
        finally
        {
            oneReadAtATime.Release();
        }
    }

    private static void ShowDarkOnLight(PixelImage image)
    {
        const int background = 55, contrast = 130;
        for (var pixel = 0; pixel < image.ByteCount; pixel += PixelImage.BytesPerPixel)
        {
            var light = PixelImage.Luminance(image.Bgra[pixel + 2], image.Bgra[pixel + 1], image.Bgra[pixel]);
            image.Bgra.AsSpan(pixel, PixelImage.BytesPerPixel - 1).Fill((byte)(255 - Math.Clamp((light - background) * 255 / contrast, 0, 255)));
        }
    }

    public void ReleaseBuffers()
    {
        if (!oneReadAtATime.Wait(0)) return;
        croppedPixels.Release();
        upscaler.Release();
        oneReadAtATime.Release();
    }
}
