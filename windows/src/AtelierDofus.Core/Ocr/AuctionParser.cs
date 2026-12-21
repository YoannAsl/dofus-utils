using System.Text.RegularExpressions;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Ocr;

public static partial class AuctionParser
{
    private static readonly int[] DofusLots = [1, 10, 100, 1000];
    private static readonly string[] NotItemNames = ["lot", "prix", "quantite", "acheter"];

    private readonly record struct Row<T>(double Y, T Value);

    public static AuctionReading Parse(OcrDocument document)
    {
        var lines = document.Lines;
        if (FindTableHeaders(lines) is not var (lotHeader, priceHeader))
        {
            return new(ExtractItemName(lines), ExtractDisplayedAverage(lines), [], [AuctionWarning.TableNotFound], null);
        }

        var warnings = new List<AuctionWarning>();
        var auctionLines = LinesAroundTable(lines, lotHeader, priceHeader);
        var priceRows = ExtractPriceRows(auctionLines, priceHeader);
        var quantities = ResolveQuantities(ExtractQuantityRows(auctionLines, lotHeader), priceRows, warnings);
        var lots = quantities.Zip(priceRows, (quantity, price) => new LotOffer(quantity, price.Value)).ToList();
        var table = new AuctionTable(lotHeader, priceHeader, ExtractActionRows(auctionLines, priceHeader).Count);
        return new(ExtractItemName(auctionLines), ExtractDisplayedAverage(auctionLines), lots, warnings, table) { Level = ExtractLevel(auctionLines) };
    }

    private static (OcrBox Lot, OcrBox Price)? FindTableHeaders(IReadOnlyList<OcrLine> lines)
    {
        var words = lines.SelectMany(line => line.Words).ToList();
        var lots = words.Where(word => GameText.NormalizeOcr(word.Text) == "lot").Select(word => word.Box).ToList();
        var prices = words.Where(word => GameText.NormalizeOcr(word.Text) == "prix").Select(word => word.Box).ToList();

        (OcrBox, OcrBox)? best = null;
        var bestScore = double.PositiveInfinity;
        foreach (var lot in lots)
        {
            foreach (var price in prices)
            {
                if (price.CenterX <= lot.CenterX) continue;
                var verticalGap = Math.Abs(price.CenterY - lot.CenterY);
                if (verticalGap > 30) continue;
                var score = verticalGap + Math.Abs(price.CenterX - lot.CenterX - 220) / 10;
                if (score >= bestScore) continue;
                bestScore = score;
                best = (lot, price);
            }
        }
        return best;
    }

    private static List<OcrLine> LinesAroundTable(IReadOnlyList<OcrLine> lines, OcrBox lotHeader, OcrBox priceHeader)
    {
        var actionRows = ExtractActionRows(lines, priceHeader);
        var bottom = actionRows.Count > 0 ? actionRows.Max(row => row.Value.Box.Bottom) + 24 : lotHeader.Y + 240;
        var right = actionRows.Count > 0 ? actionRows.Max(row => row.Value.Box.Right) + 24 : priceHeader.X + 180;
        var left = lotHeader.X - 260;
        var top = lotHeader.Y - 180;
        return [.. lines.Where(line => line.Box.Bottom >= top && line.Box.Y <= bottom && line.Box.Right >= left && line.Box.X <= right)];
    }

    private static string? ExtractItemName(IReadOnlyList<OcrLine> lines)
    {
        var readingOrder = lines.OrderBy(line => line.Box.Y).ThenBy(line => line.Box.X).ToList();

        if (readingOrder.Find(line => GameText.NormalizeOcr(line.Text).StartsWith("niv", StringComparison.Ordinal)) is { } level)
        {
            var above = lines.Where(line => line.Box.Y < level.Box.Y && line.Box.Y > level.Box.Y - 80 && Math.Abs(line.Box.X - level.Box.X) < 24);
            if (above.MaxBy(line => line.Box.Y) is { } name) return name.Text.Trim();
        }

        if (readingOrder.Find(line => GameText.NormalizeOcr(line.Text).Contains("prix moyen", StringComparison.Ordinal)) is { } average)
        {
            var above = lines.Where(line =>
                line.Box.Y < average.Box.Y && line.Box.X <= average.Box.X + 80 && !GameText.NormalizeOcr(line.Text).Contains("niv", StringComparison.Ordinal));
            if (above.MinBy(line => line.Box.Y) is { } name) return name.Text.Trim();
        }

        return readingOrder.Find(line => !NotItemNames.Any(prefix => GameText.NormalizeOcr(line.Text).StartsWith(prefix, StringComparison.Ordinal)))?.Text.Trim();
    }

    private static int? ExtractLevel(IReadOnlyList<OcrLine> lines)
    {
        var levels = lines.Select(line => LevelLabel().Match(line.Text)).Where(match => match.Success).ToList();
        return levels.Count > 0 && int.TryParse(levels[0].Groups[1].Value, out var level) ? level : null;
    }

    private static long? ExtractDisplayedAverage(IReadOnlyList<OcrLine> lines)
    {
        foreach (var line in lines)
        {
            if (!GameText.NormalizeOcr(line.Text).Contains("prix moyen", StringComparison.Ordinal)) continue;
            var label = AveragePriceLabel().Match(line.Text);
            if (label.Success && ParseNumber(line.Text[(label.Index + label.Length)..]) is { } value) return value;
        }
        return null;
    }

    private static List<Row<long>> ExtractPriceRows(IReadOnlyList<OcrLine> lines, OcrBox priceHeader)
    {
        var actionYs = ExtractActionRows(lines, priceHeader).ConvertAll(row => row.Y);
        var tolerance = RowTolerance(actionYs, 16);
        var rows = new List<Row<long>>();
        foreach (var line in lines)
        {
            if (line.Box.Y <= priceHeader.Y + 15) continue;
            if (line.Box.CenterX < priceHeader.X - 80 || line.Box.CenterX > priceHeader.X + 60) continue;
            if (actionYs.Count > 0 && !actionYs.Any(y => Math.Abs(line.Box.CenterY - y) <= tolerance)) continue;
            if (line.Words.Any(IsBuyWord)) continue;
            if (ParseNumber(line.Text) is { } value) rows.Add(new(line.Box.CenterY, value));
        }
        return MergeSplitRows(rows);
    }

    private static List<Row<OcrLine>> ExtractActionRows(IReadOnlyList<OcrLine> lines, OcrBox priceHeader)
    {
        var rows = new List<Row<OcrLine>>();
        foreach (var line in lines.OrderBy(line => line.Box.CenterY))
        {
            if (line.Box.Y <= priceHeader.Y + 15) continue;
            if (line.Box.CenterX < priceHeader.CenterX + 20 || line.Box.CenterX > priceHeader.CenterX + 240) continue;
            if (!line.Words.Any(IsBuyWord)) continue;
            if (rows.Count > 0 && Math.Abs(rows[^1].Y - line.Box.CenterY) < 8) continue;
            rows.Add(new(line.Box.CenterY, line));
        }
        return rows;
    }

    internal static bool IsBuyWord(OcrWord word) => GameText.NormalizeOcr(word.Text).StartsWith("achete", StringComparison.Ordinal);

    private static List<Row<int>> ExtractQuantityRows(IReadOnlyList<OcrLine> lines, OcrBox lotHeader)
    {
        var rows = new List<Row<long>>();
        foreach (var line in lines)
        {
            if (line.Box.Y <= lotHeader.Y + 15) continue;
            if (line.Box.CenterX < lotHeader.X - 30 || line.Box.CenterX > lotHeader.X + 80) continue;
            if (ParseNumber(line.Text) is { } value && DofusLots.Any(lot => lot == value)) rows.Add(new(line.Box.CenterY, value));
        }
        return MergeSplitRows(rows).ConvertAll(row => new Row<int>(row.Y, (int)row.Value));
    }

    private static List<Row<long>> MergeSplitRows(IEnumerable<Row<long>> rows)
    {
        var merged = new List<Row<long>>();
        foreach (var row in rows.OrderBy(row => row.Y))
        {
            if (merged.Count == 0 || Math.Abs(merged[^1].Y - row.Y) >= 8) merged.Add(row);
            else if (row.Value.ToString().Length > merged[^1].Value.ToString().Length) merged[^1] = merged[^1] with { Value = row.Value };
        }
        return merged;
    }

    private static IReadOnlyList<int> ResolveQuantities(List<Row<int>> quantityRows, List<Row<long>> priceRows, List<AuctionWarning> warnings)
    {
        if (InferQuantities(quantityRows, priceRows) is { } inferred) return inferred;
        if (priceRows.Count <= DofusLots.Length)
        {
            warnings.Add(AuctionWarning.QuantitiesAssumed);
            return DofusLots[..priceRows.Count];
        }
        warnings.Add(AuctionWarning.QuantitiesMismatched);
        return quantityRows.ConvertAll(row => row.Value);
    }

    private static List<int>? InferQuantities(List<Row<int>> quantityRows, List<Row<long>> priceRows)
    {
        if (priceRows.Count == 0 || quantityRows.Count == 0) return null;
        if (quantityRows.Count == priceRows.Count) return quantityRows.ConvertAll(row => row.Value);

        var offsets = MatchQuantitiesToPrices(quantityRows, priceRows).Select(match => Array.IndexOf(DofusLots, match.Quantity) - match.PriceIndex).Distinct().ToList();
        if (offsets.Count != 1) return null;
        var offset = offsets[0];
        if (offset < 0 || offset + priceRows.Count > DofusLots.Length) return null;
        return [.. DofusLots.Skip(offset).Take(priceRows.Count)];
    }

    private static List<(int PriceIndex, int Quantity)> MatchQuantitiesToPrices(List<Row<int>> quantityRows, List<Row<long>> priceRows)
    {
        var tolerance = RowTolerance(priceRows.ConvertAll(row => row.Y), 14);
        var matches = new List<(int PriceIndex, int Quantity)>();
        foreach (var quantity in quantityRows)
        {
            var nearest = Enumerable.Range(0, priceRows.Count).MinBy(index => Math.Abs(priceRows[index].Y - quantity.Y));
            if (matches.Any(match => match.PriceIndex == nearest)) return [];
            if (Math.Abs(priceRows[nearest].Y - quantity.Y) <= tolerance) matches.Add((nearest, quantity.Value));
        }
        return matches;
    }

    private static double RowTolerance(List<double> sortedYs, double minimum)
    {
        var gaps = sortedYs.Zip(sortedYs.Skip(1), (y, next) => next - y).Where(gap => gap > 0).ToList();
        return gaps.Count == 0 ? minimum : Math.Max(minimum, gaps.Min() * 0.45);
    }

    private static long? ParseNumber(string text)
    {
        if (!text.Any(char.IsDigit)) return null;
        var digits = string.Concat(text.Replace('o', '0').Replace('O', '0').Where(char.IsDigit));
        return long.TryParse(digits, out var value) ? value : null;
    }

    [GeneratedRegex(@"prix\s+moyen\s*:?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AveragePriceLabel();

    [GeneratedRegex(@"^\s*niv\w*\W+(\d{1,3})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LevelLabel();
}
