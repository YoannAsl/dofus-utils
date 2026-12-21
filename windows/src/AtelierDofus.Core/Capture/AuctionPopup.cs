using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Capture;

public sealed record PopupReading(AuctionReading Reading, PixelRect Region);

public static class AuctionPopup
{
    public const int SmallTextUpscale = 2;
    private const int SecondLookUpscale = 3;

    private const double LotToPriceDistance = 212;
    private const double LeftOfLot = 25;
    private const double RightOfLot = 350;
    private const double AboveLot = 185;
    private const double BelowLot = 185;
    private const double BuyButtonWidth = 69;
    private const double LeftOfButtons = 300;
    private const double RightOfButtons = 100;
    private const double AboveFirstButton = 250;
    private const double BelowLastButton = 150;
    private const double SameColumn = 15;

    public static PixelRect RegionOf(AuctionTable table, PixelRect bounds)
    {
        var lot = table.LotHeader;
        var scale = (table.PriceHeader.X - lot.X) / LotToPriceDistance;
        return PixelRect.FromEdges(
            (int)(lot.X - LeftOfLot * scale),
            (int)(lot.Y - AboveLot * scale),
            (int)(lot.X + RightOfLot * scale),
            (int)(lot.Y + BelowLot * scale)).Intersect(bounds);
    }

    public static async Task<PopupReading?> ReadInAsync(IScreenTextReader reader, PixelImage frame, PixelRect region, CancellationToken cancellation = default)
    {
        var first = await ReadOnceAsync(reader, frame, region, SmallTextUpscale, cancellation).ConfigureAwait(false);
        if (first is not { Reading.HasUnreadPrices: true }) return first;
        var second = await ReadOnceAsync(reader, frame, first.Region, SecondLookUpscale, cancellation).ConfigureAwait(false);
        return second is { Reading.IsClear: true } ? second : first;
    }

    private static async Task<PopupReading?> ReadOnceAsync(IScreenTextReader reader, PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation)
    {
        var document = await reader.ReadAsync(frame, region, upscale, cancellation).ConfigureAwait(false);
        var reading = AuctionParser.Parse(document);
        if (reading.Table is not { } table) return null;
        var popup = RegionOf(table, frame.Bounds);
        return new(reading with { RawText = TextInside(document, popup) }, popup);
    }

    public static async Task<PopupReading?> FindInAsync(IScreenTextReader reader, PixelImage image, CancellationToken cancellation = default)
    {
        var rough = await reader.ReadAsync(image, image.Bounds, 1, cancellation).ConfigureAwait(false);
        if (Locate(rough, image.Bounds) is { } region && await ReadInAsync(reader, image, region, cancellation).ConfigureAwait(false) is { Reading.IsClear: true } clear) return clear;

        if (await ReadInAsync(reader, image, image.Bounds, cancellation).ConfigureAwait(false) is not { } whole) return null;
        return await ReadInAsync(reader, image, whole.Region, cancellation).ConfigureAwait(false) ?? whole;
    }

    public static PixelRect? Locate(OcrDocument document, PixelRect bounds)
    {
        if (AuctionParser.Parse(document).Table is { BuyButtons: > 0 } table) return RegionOf(table, bounds);

        var buttons = document.Lines.SelectMany(line => line.Words).Where(AuctionParser.IsBuyWord).Select(word => word.Box).ToList();
        if (buttons.Count == 0) return null;
        var column = buttons.Select(button => buttons.Where(other => Math.Abs(other.X - button.X) < SameColumn).ToList()).MaxBy(aligned => aligned.Count)!;
        var area = OcrBox.Union(column);
        var scale = column.Max(button => button.Width) / BuyButtonWidth;
        return PixelRect.FromEdges(
            (int)(area.X - LeftOfButtons * scale),
            (int)(area.Y - AboveFirstButton * scale),
            (int)(area.X + RightOfButtons * scale),
            (int)(area.Bottom + BelowLastButton * scale)).Intersect(bounds);
    }

    private static string TextInside(OcrDocument document, PixelRect popup) =>
        string.Join('\n', document.Lines.Where(line => popup.Contains(line.Box.CenterX, line.Box.CenterY)).Select(line => line.Text));

    public static bool MightShowPopup(OcrDocument document) =>
        document.Lines.SelectMany(line => line.Words).Any(word => AuctionParser.IsBuyWord(word) || GameText.NormalizeOcr(word.Text) is "lot" or "prix");
}
