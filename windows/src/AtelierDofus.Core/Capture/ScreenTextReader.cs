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
}

public sealed class UpscalingTextReader(ITextRecognizer recognizer) : IScreenTextReader
{
    public async Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default)
    {
        var area = region.Intersect(frame.Bounds);
        if (area.IsEmpty) return OcrDocument.Empty;
        var factor = Math.Max(1, Math.Min(upscale, recognizer.LongestSide / Math.Max(area.Width, area.Height)));
        var enlarged = await Task.Run(() => LanczosUpscaler.Upscale(area == frame.Bounds ? frame : frame.Crop(area), factor), cancellation).ConfigureAwait(false);
        var document = await recognizer.RecognizeAsync(enlarged, cancellation).ConfigureAwait(false);
        return document.ToSource(factor, area.X, area.Y);
    }
}
