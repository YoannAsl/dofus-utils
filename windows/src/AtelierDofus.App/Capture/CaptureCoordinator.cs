using System.Diagnostics;
using System.Windows.Threading;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.App.Capture;

public sealed class CaptureCoordinator : IDisposable
{
    private readonly IScreenTextReader reader;
    private readonly PriceCapture capture;
    private readonly SalesCapture salesCapture;
    private readonly GameSaleStore sales;
    private readonly CaptureOverlay overlay;
    private readonly Dispatcher dispatcher;
    private bool readingOnRequest;
    private (PixelRect GameArea, PixelRect Panel) hunt;

    public CaptureCoordinator(IScreenTextReader reader, PriceCapture capture, SalesCapture salesCapture, GameSaleStore sales, CaptureOverlay overlay, Dispatcher dispatcher)
    {
        this.reader = reader;
        this.capture = capture;
        this.salesCapture = salesCapture;
        this.sales = sales;
        this.overlay = overlay;
        this.dispatcher = dispatcher;
        Watch = new(reader, () => overlay.BoundsOnScreen, (seen, gameArea) => dispatcher.InvokeAsync(() => HandleWatchEventAsync(seen, gameArea)).Task.Unwrap());
    }

    public event Action<SavedPrice>? Saved;
    public event Action<GameSaleMatch>? SalesHandled;
    public event Action<GameSaleMatch>? SalesTakenBack;
    public event Action<WatchEvent>? HuntSeen;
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

    public void Undo(GameSaleMatch match)
    {
        sales.TakeBack(match.Added);
        overlay.Hide();
        SalesTakenBack?.Invoke(match);
    }

    public void Dispose() => Watch.Dispose();

    private Task HandleWatchEventAsync(WatchEvent seen, PixelRect gameArea)
    {
        switch (seen)
        {
            case WatchEvent.PopupRead read:
                return HandleReadingAsync(read.Reading, read.Preview, CaptureTrigger.Automatic, gameArea, read.Region);
            case WatchEvent.SalesRead read:
                HandleSales(read.Reading, gameArea, read.Region);
                break;
            case WatchEvent.HuntRead read:
                hunt = (gameArea, read.Reading.Region.Offset(gameArea.X, gameArea.Y));
                HuntSeen?.Invoke(read);
                break;
            case WatchEvent.HuntClosed:
                HuntSeen?.Invoke(seen);
                break;
            case WatchEvent.SalesClosed:
                salesCapture.ForgetOpenWindow();
                break;
            default:
                capture.ForgetOpenPopup();
                break;
        }
        return Task.CompletedTask;
    }

    public void ShowHunt(HuntNotice notice) => overlay.ShowHunt(notice.Heading, notice.Details, hunt.GameArea, hunt.Panel, notice.Copy, notice.IsBrief);

    public void HideHunt() => overlay.HideHunt();

    public void PutBack(GameSaleMatch match) => sales.PutBack(match);

    private void HandleSales(SalesHistoryReading reading, PixelRect gameArea, PixelRect windowInGame)
    {
        var window = windowInGame.Offset(gameArea.X, gameArea.Y);
        switch (salesCapture.Handle(reading))
        {
            case SalesOutcome.Handled { Match: var match, Unread: var unread }:
                overlay.ShowSales(match.Heading(), match.Details(unread), gameArea, window, match.Added.Count > 0 ? () => Undo(match) : null);
                if (match.Sales.Count > 0) SalesHandled?.Invoke(match);
                break;
            case SalesOutcome.NotSaved { Problem: var problem }:
                overlay.ShowMessage("Ventes non ajoutées", problem.Explanation(), gameArea, window);
                break;
        }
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

    public static string Explanation(this SalesProblem problem) => problem switch
    {
        SalesProblem.CatalogueMissing => "La liste des objets n’est pas encore téléchargée. Rouvre l’historique dans une minute.",
        SalesProblem.UnsoldItemsMixedIn => "Des invendus sont mélangés aux ventes. N’affiche que les objets vendus avec le filtre du jeu.",
        SalesProblem.DatesAmbiguous => "Impossible de distinguer le jour du mois dans les dates.",
        _ => "Les prix lus ne correspondent pas au total affiché. Rouvre l’historique pour réessayer.",
    };

    public static string Heading(this GameSaleMatch match) =>
        match.Added.Count > 0 ? $"{Sales(match.Added.Count)} {French.Plural(match.Added.Count, "ajoutée")}"
        : match.AlreadyNoted.Count > 0 ? $"{Sales(match.AlreadyNoted.Count)} déjà {French.Plural(match.AlreadyNoted.Count, "notée")}"
        : match.Waiting.Count > 0 ? $"{Sales(match.Waiting.Count)} à vérifier"
        : "Vente mal lue";

    public static string TakenBack(this GameSaleMatch match) => $"{Sales(match.Added.Count)} {French.Plural(match.Added.Count, "annulée")}";

    public static string Details(this GameSaleMatch match, int unread)
    {
        var main = match.Added.Count > 0 ? match.Added : match.AlreadyNoted.Count > 0 ? match.AlreadyNoted : match.Waiting;
        return string.Join(" · ", new[]
        {
            main.Count == 0 ? "" : main is [var only] ? $"{only.Item.Name}, {French.Money(only.Row.Amount)}" : French.Money(main.Sum(sale => sale.Row.Amount)),
            match.Added.Count > 0 && match.AlreadyNoted.Count > 0 ? $"{French.Number(match.AlreadyNoted.Count)} déjà {French.Plural(match.AlreadyNoted.Count, "notée")}" : "",
            match.Waiting.Count > 0 && main != match.Waiting ? $"{French.Number(match.Waiting.Count)} à vérifier dans le suivi" : "",
            match.Waiting.Count > 0 && main == match.Waiting ? "plus de craft en stock, à voir dans le suivi" : "",
            unread > 0 ? $"{French.Number(unread)} {French.Plural(unread, "ligne")} mal {French.Plural(unread, "lue")}, non {French.Plural(unread, "ajoutée")}" : "",
        }.Where(part => part.Length > 0));
    }

    private static string Sales(int count) => $"{French.Number(count)} {French.Plural(count, "vente")}";

    public static string Summary(this SavedPrice saved) => $"{saved.Item.Name} : {French.Price(saved.Price)} k/u enregistré";
}
