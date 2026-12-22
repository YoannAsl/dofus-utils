using System.Runtime.InteropServices.WindowsRuntime;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using Windows.Graphics.Imaging;
using OcrEngine = Windows.Media.Ocr.OcrEngine;

namespace AtelierDofus.App.Platform;

public sealed class WindowsTextRecognizer : ITextRecognizer
{
    private static readonly SemaphoreSlim OneRecognitionAtATime = new(1, 1);

    private readonly Lazy<OcrEngine> engine = new(() =>
        FrenchEngine() ?? OcrEngine.TryCreateFromUserProfileLanguages() ?? throw new InvalidOperationException("La reconnaissance de texte de Windows n’est installée pour aucune langue de ton profil."));

    public int LongestSide => (int)OcrEngine.MaxImageDimension;

    public async Task<OcrDocument> RecognizeAsync(PixelImage image, CancellationToken cancellation = default)
    {
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(image.Bgra.AsBuffer(0, image.ByteCount), BitmapPixelFormat.Bgra8, image.Width, image.Height, BitmapAlphaMode.Ignore);
        await OneRecognitionAtATime.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            var result = await engine.Value.RecognizeAsync(bitmap).AsTask(cancellation).ConfigureAwait(false);
            return new([.. result.Lines.Select(line => new OcrLine(line.Text, [.. line.Words.Select(ToWord)]))]);
        }
        finally
        {
            OneRecognitionAtATime.Release();
        }
    }

    private static OcrEngine? FrenchEngine() =>
        OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(language => language.LanguageTag.StartsWith("fr", StringComparison.OrdinalIgnoreCase)) is { } french ? OcrEngine.TryCreateFromLanguage(french) : null;

    private static OcrWord ToWord(Windows.Media.Ocr.OcrWord word) =>
        new(word.Text, new(word.BoundingRect.X, word.BoundingRect.Y, word.BoundingRect.Width, word.BoundingRect.Height));
}
