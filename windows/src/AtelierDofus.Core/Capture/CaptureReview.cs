using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.Capture;

public enum CaptureProblem
{
    ItemUnknown,
    CatalogUnavailable,
    PriceUnread,
    LotsToCheck,
    PriceSuspicious,
}

public sealed record CaptureReview(AuctionReading Reading, CaptureProblem Problem, DateTimeOffset SeenAt, int Times, string? ImageName);
