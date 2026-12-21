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

    void ReleaseBuffers();
}

public sealed class UpscalingTextReader(ITextRecognizer recognizer) : IScreenTextReader
{
    private const int LargestKeptPerFrame = 2;

    private readonly SemaphoreSlim oneReadAtATime = new(1, 1);
    private readonly ReusableImage croppedPixels = new();
    private readonly LanczosUpscaler upscaler = new();

    public async Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default)
    {
        var area = region.Intersect(frame.Bounds);
        if (area.IsEmpty) return OcrDocument.Empty;
        var factor = Math.Max(1, Math.Min(upscale, recognizer.LongestSide / Math.Max(area.Width, area.Height)));
        await oneReadAtATime.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            var enlarged = await Task.Run(() => upscaler.Upscale(area == frame.Bounds ? frame : frame.Crop(area, croppedPixels), factor), cancellation).ConfigureAwait(false);
            var document = await recognizer.RecognizeAsync(enlarged, cancellation).ConfigureAwait(false);
            if (enlarged.Bounds.Area > frame.Bounds.Area * LargestKeptPerFrame) upscaler.Release();
            return document.ToSource(factor, area.X, area.Y);
        }
        finally
        {
            oneReadAtATime.Release();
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
