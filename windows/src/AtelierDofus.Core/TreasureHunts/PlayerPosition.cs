using System.Globalization;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.TreasureHunts;

public static partial class PlayerPosition
{
    private const double ShareOfWidth = 0.3;
    private const double ShareOfHeight = 0.14;

    public static PixelRect AreaIn(PixelImage frame) => new(0, 0, (int)(frame.Width * ShareOfWidth), (int)(frame.Height * ShareOfHeight));

    public static async Task<MapPosition?> ReadAsync(IScreenTextReader reader, PixelImage corner, CancellationToken cancellation = default)
    {
        var first = Find(await reader.ReadAsync(corner, corner.Bounds, 2, cancellation).ConfigureAwait(false));
        if (first is null) return null;
        var second = Find(await reader.ReadAsDarkOnLightAsync(corner, corner.Bounds, 3, cancellation).ConfigureAwait(false));
        return first == second ? first : null;
    }

    public static MapPosition? Find(OcrDocument document)
    {
        var found = document.Lines.Select(line => Written().Match(GameText.NormalizeOcr(line.Text))).Where(match => match.Success).ToList();
        return found is [var only] ? new(int.Parse(only.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(only.Groups[2].Value, CultureInfo.InvariantCulture)) : null;
    }

    [GeneratedRegex(@"^(-?\d{1,2})\s*[,.]\s*(-?\d{1,2})\s*[^\w\s-]\s*niveau\b")]
    private static partial Regex Written();
}
