using System.Diagnostics;
using System.Windows.Threading;
using AtelierDofus.App.Platform;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Text;

namespace AtelierDofus.App.Capture;

public sealed class CaptureCoordinator : IDisposable
{
    private readonly IScreenTextReader reader;
    private readonly PriceCapture capture;
    private readonly CaptureOverlay overlay;
    private readonly Dispatcher dispatcher;
    private bool readingOnRequest;

    public CaptureCoordinator(IScreenTextReader reader, PriceCapture capture, CaptureOverlay overlay, Dispatcher dispatcher)
    {
        this.reader = reader;
        this.capture = capture;
        this.overlay = overlay;
        this.dispatcher = dispatcher;
        Watch = new(reader, () => overlay.BoundsOnScreen, (seen, gameArea) => dispatcher.InvokeAsync(() => HandleWatchEventAsync(seen, gameArea)).Task.Unwrap());
    }

    public event Action<SavedPrice>? Saved;
    public event Action<string>? Failed;
    public event Action? ImageReadingStarted;
    public event Action? ImageNeedsReview;

    public AuctionWatchService Watch { get; }

    public async Task CaptureGameAsync()
    {
        if (readingOnRequest) return;
        readingOnRequest = true;
        try
        {
            if (DofusWindow.InForeground() is not { } window)
            {
                Failed?.Invoke("Dofus n’est pas au premier plan.");
                return;
            }
            using var grabber = new ScreenGrabber();
            var frame = grabber.Grab(window.ClientArea);
            var found = await AuctionPopup.FindInAsync(reader, frame);
            if (found is null)
            {
                overlay.ShowMessage("Aucun objet trouvé", "Ouvre un objet dans l’hôtel de vente, puis réessaie.", window.ClientArea, null);
                return;
            }
            await HandleReadingAsync(found.Reading, frame.Crop(found.Region), CaptureTrigger.Requested, window.ClientArea, found.Region);
        }
        catch (Exception error)
        {
            Trace.TraceError($"Capture : {error}");
            Failed?.Invoke($"Capture illisible : {error.Message}");
        }
        finally
        {
            readingOnRequest = false;
        }
    }

    public async Task ReadImageAsync(PixelImage image)
    {
        ImageReadingStarted?.Invoke();
        try
        {
            var found = await AuctionPopup.FindInAsync(reader, image);
            if (found is null)
            {
                Failed?.Invoke("Aucun objet de l’hôtel de vente sur cette image.");
                return;
            }
            var outcome = await capture.HandleAsync(found.Reading, image.Crop(found.Region), CaptureTrigger.Requested);
            if (outcome is CaptureOutcome.Saved { Price: var saved }) Saved?.Invoke(saved);
            else ImageNeedsReview?.Invoke();
        }
        catch (Exception error)
        {
            Trace.TraceError($"Capture : {error}");
            Failed?.Invoke($"Capture illisible : {error.Message}");
        }
    }

    public void Undo(SavedPrice saved)
    {
        capture.Undo(saved);
        overlay.Hide();
    }

    public void Dispose() => Watch.Dispose();

    private Task HandleWatchEventAsync(WatchEvent seen, PixelRect gameArea)
    {
        if (seen is WatchEvent.PopupRead read) return HandleReadingAsync(read.Reading, read.Preview, CaptureTrigger.Automatic, gameArea, read.Region);
        capture.ForgetOpenPopup();
        return Task.CompletedTask;
    }

    private async Task HandleReadingAsync(AuctionReading reading, PixelImage preview, CaptureTrigger trigger, PixelRect gameArea, PixelRect popupInGame)
    {
        var popup = popupInGame.Offset(gameArea.X, gameArea.Y);
        switch (await capture.HandleAsync(reading, preview, trigger))
        {
            case CaptureOutcome.Saved { Price: var saved }:
                overlay.ShowSaved(saved, gameArea, popup, () => Undo(saved));
                Saved?.Invoke(saved);
                break;
            case CaptureOutcome.ToReview { Review: var review }:
                overlay.ShowMessage(review.Problem.Title(), $"{review.Reading.ItemName ?? "Nom illisible"}. Rien n’est enregistré, à vérifier dans Atelier Dofus.", gameArea, popup);
                break;
        }
    }
}

public static class CaptureWording
{
    public static string Title(this CaptureProblem problem) => problem switch
    {
        CaptureProblem.ItemUnknown => "Objet non reconnu",
        CaptureProblem.CatalogUnavailable => "Catalogue DofusDB indisponible",
        CaptureProblem.PriceUnread => "Prix non lu",
        CaptureProblem.PriceSuspicious => "Prix à confirmer",
        _ => "Lots à vérifier",
    };

    public static string? Explanation(this CaptureReview review) => review.Problem switch
    {
        CaptureProblem.PriceSuspicious when PriceDoubt.About(review.Reading) is { } doubt =>
            $"Le lot ×{French.Number(doubt.Lot.Quantity)} revient à {UnitPrice(doubt.Lot.UnitPrice)} k/u, contre {UnitPrice(doubt.Reference)} k/u {(doubt.IsAgainstDisplayedAverage ? "de prix moyen" : "pour le lot suivant")}. Il manque peut-être des chiffres.",
        _ when review.Reading.Warnings.Contains(AuctionWarning.PriceDigitsMissing) => "Il manque des chiffres dans au moins un prix. Saisis celui que tu vois sur la capture.",
        _ when review.Reading.Warnings.Contains(AuctionWarning.PriceMissing) => "Le prix d’au moins un lot n’a pas été lu. Saisis celui que tu vois sur la capture.",
        _ => null,
    };

    private static string UnitPrice(double price) => French.Price(Math.Max(1, (long)Math.Round(price)));

    public static string Summary(this SavedPrice saved) => $"{saved.Item.Name} : {French.Price(saved.Price)} k/u enregistré";
}
