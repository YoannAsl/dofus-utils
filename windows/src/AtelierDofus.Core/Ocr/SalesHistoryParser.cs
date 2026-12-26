using System.Text.RegularExpressions;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Ocr;

public sealed record SalesTable(OcrBox CategoryHeader, OcrBox PriceHeader)
{
    private const double CategoryToPriceEnd = 382;

    public double Scale => (PriceHeader.Right - CategoryHeader.X) / CategoryToPriceEnd;

    public double Across(double distance) => CategoryHeader.X + distance * Scale;

    public double Down(double distance) => PriceHeader.CenterY + distance * Scale;

    public PixelRect Area(double left, double top, double right, double bottom) => PixelRect.FromEdges((int)Across(left), (int)Down(top), (int)Across(right), (int)Down(bottom));
}

public static partial class SalesHistoryParser
{
    private const double SameRow = 10;
    private const double RowHeight = 36.6;
    private const double ListTop = 18;
    private const double FooterMargin = 17;
    private const double DateEnd = -300;
    private const double NameStart = -233;
    private const double CategoryEnd = 105;
    private const double QuantityStart = 133;
    private const double QuantityEnd = 215;
    private const double DigitHeight = 5;
    private const double WidestOne = 5.2;
    private const double PriceStart = 225;
    private const double PriceEnd = 387;
    private const double PriceMisalignment = 8;
    private const double FilterStart = -213;
    private const double FilterEnd = -72;
    private const double FilterTop = -62;
    private const double FilterBottom = -30;
    private const int HeaderMisreadings = 1;
    private const int TitleMisreadings = 2;

    public static SalesTable? FindTable(OcrDocument document)
    {
        var words = document.Lines.SelectMany(line => line.Words).Select(word => (Text: GameText.NormalizeOcr(word.Text), word.Box)).ToList();
        if (!words.Exists(word => word.Text.Contains("invendus", StringComparison.Ordinal))) return null;
        var tables =
            from category in words where IsHeader(category.Text, "categorie")
            from quantity in words where IsHeader(quantity.Text, "quantite") && FollowsOnTheRow(category.Box, quantity.Box)
            from price in words where price.Text == "prix" && FollowsOnTheRow(quantity.Box, price.Box)
            select new SalesTable(category.Box, price.Box);
        return tables.FirstOrDefault();
    }

    private static bool IsHeader(string read, string header) => Math.Abs(read.Length - header.Length) <= HeaderMisreadings && EditDistance.Between(read, header) <= HeaderMisreadings;

    public static PixelRect FilterArea(SalesTable table) => table.Area(FilterStart, FilterTop, FilterEnd, FilterBottom);

    public static SalesHistoryReading? Parse(OcrDocument document, PixelImage screen)
    {
        if (FindTable(document) is not { } table) return null;
        var words = document.Lines.SelectMany(line => line.Words).ToList();
        if (!ShowsTitle(words, table) || FindFooter(words, table) is not { } footer) return null;

        var listTop = table.Down(ListTop);
        var listBottom = footer.Box.CenterY - FooterMargin * table.Scale;
        var rows = InRows(words.Where(word => word.Box.CenterY > table.Down(SameRow) && word.Box.CenterY < listBottom), table).Where(row => IsSale(row, table)).ToList();
        var whole = rows.Where(row => row.TrueForAll(word => word.Box.Y >= listTop && word.Box.Bottom <= listBottom)).ToList();
        var reachesTheFooter = rows.Count > 0 && rows[^1].Average(word => word.Box.CenterY) + RowHeight * 1.6 * table.Scale > listBottom;
        return new(
            whole.ConvertAll(row => ReadLine(row, table, screen)),
            footer.Sold,
            footer.Unsold,
            ReadTotal(words, table, footer.Box),
            ShowsOnlySales(words, table),
            reachesTheFooter || whole.Count < rows.Count,
            RowHeight * table.Scale);
    }

    private static bool FollowsOnTheRow(OcrBox left, OcrBox right) => right.X > left.Right && Math.Abs(right.CenterY - left.CenterY) < left.Height;

    private static bool ShowsTitle(List<OcrWord> words, SalesTable table) =>
        words.Exists(word => word.Box.Bottom < table.Down(FilterTop) && EditDistance.Between(GameText.NormalizeOcr(word.Text), "historique") <= TitleMisreadings);

    private static bool ShowsOnlySales(List<OcrWord> words, SalesTable table)
    {
        var area = FilterArea(table);
        var filter = words.Where(word => area.Contains(word.Box.CenterX, word.Box.CenterY)).Select(word => GameText.NormalizeOcr(word.Text)).Where(word => word.Length > 1);
        return filter.ToList() is ["vendus"];
    }

    private static (OcrBox Box, long? Sold, long? Unsold)? FindFooter(List<OcrWord> words, SalesTable table)
    {
        var below = words.Where(word => word.Box.X > table.Across(QuantityEnd) && word.Box.Y > table.Down(ListTop));
        foreach (var row in InRows(below, table))
        {
            var unsold = row.FindIndex(word => GameText.NormalizeOcr(word.Text).Contains("invendus", StringComparison.Ordinal));
            if (unsold < 0) continue;
            return (row[unsold].Box, NumberIn(row[..unsold]), NumberIn(row[(unsold + 1)..]));
        }
        return null;
    }

    private static long? ReadTotal(List<OcrWord> words, SalesTable table, OcrBox footer)
    {
        var below = words.Where(word => word.Box.X > table.Across(QuantityEnd) && word.Box.Y > footer.Bottom);
        foreach (var row in InRows(below, table))
        {
            var label = row.FindIndex(word => GameText.NormalizeOcr(word.Text).StartsWith("total", StringComparison.Ordinal));
            if (label >= 0) return NumberIn(row[(label + 1)..]);
        }
        return null;
    }

    private static List<List<OcrWord>> InRows(IEnumerable<OcrWord> words, SalesTable table)
    {
        var rows = new List<List<OcrWord>>();
        foreach (var word in words.OrderBy(word => word.Box.CenterY))
        {
            if (rows.Count > 0 && word.Box.CenterY - rows[^1][0].Box.CenterY < SameRow * table.Scale) rows[^1].Add(word);
            else rows.Add([word]);
        }
        foreach (var row in rows) row.Sort((left, right) => left.Box.X.CompareTo(right.Box.X));
        return rows;
    }

    private static bool IsSale(List<OcrWord> row, SalesTable table) =>
        Column(row, table, double.NegativeInfinity, DateEnd).Count > 0 || Column(row, table, 0, CategoryEnd).Count > 0 || Column(row, table, PriceStart, PriceEnd).Count > 0;

    private static SalesLine ReadLine(List<OcrWord> row, SalesTable table, PixelImage screen)
    {
        var height = row.Average(word => word.Box.CenterY);
        var name = string.Join(' ', row.Where(word => word.Box.X >= table.Across(NameStart) && word.Box.CenterX < table.Across(0)).Select(word => word.Text));
        var isWhole = Column(row, table, 0, CategoryEnd).Count > 0;
        var state = SaleBadge.Read(screen, table, height);
        var priceStart = state == SaleState.Unsold ? SaleBadge.End : PriceStart;
        var price = AuctionParser.ReadNumberFrom(WithoutKamaIcon(Column(row, table, priceStart, PriceEnd)));
        var isAligned = price is not null && Math.Abs(price.Box.Right - table.PriceHeader.Right) <= PriceMisalignment * table.Scale;
        return new(
            height,
            ReadDate(string.Concat(Column(row, table, double.NegativeInfinity, DateEnd).Select(word => word.Text))),
            name.Length > 0 && isWhole ? [name] : [],
            NumberIn(Column(row, table, QuantityStart, QuantityEnd)) ?? (ShowsOneNarrowDigit(screen, table, height) ? 1 : null),
            price is { HasMissingDigits: false, Value: > 0 } && isAligned && !HidesFirstDigits(screen, table, priceStart, price.Box) ? [price.Value] : [],
            state);
    }

    private static bool ShowsOneNarrowDigit(PixelImage screen, SalesTable table, double height)
    {
        var width = TextWidth(screen, table, table.Across(QuantityStart), table.Across(QuantityEnd), height);
        return width > 0 && width <= WidestOne * table.Scale;
    }

    private static bool HidesFirstDigits(PixelImage screen, SalesTable table, double priceStart, OcrBox price) =>
        TextWidth(screen, table, table.Across(priceStart), price.X - table.Scale, price.CenterY) > 0;

    private static int TextWidth(PixelImage screen, SalesTable table, double from, double to, double height)
    {
        var cell = PixelRect.FromEdges((int)from, (int)(height - DigitHeight * table.Scale), (int)to, (int)(height + DigitHeight * table.Scale)).Intersect(screen.Bounds);
        var (left, right) = (int.MaxValue, 0);
        for (var y = cell.Y; y < cell.Bottom; y++)
        {
            var pixels = screen.Row(y);
            for (var x = cell.X; x < cell.Right; x++)
            {
                if (PixelDifference.IsText(pixels[x])) (left, right) = (Math.Min(left, x), Math.Max(right, x + 1));
            }
        }
        return Math.Max(0, right - left);
    }

    private static List<OcrWord> Column(List<OcrWord> row, SalesTable table, double start, double end) =>
        row.FindAll(word => word.Box.CenterX >= table.Across(start) && word.Box.CenterX < table.Across(end));

    private static List<OcrWord> WithoutKamaIcon(List<OcrWord> words) => words.ConvertAll(word => word with { Text = word.Text.TrimEnd('k', 'K') });

    private static long? NumberIn(List<OcrWord> words)
    {
        var read = WithoutKamaIcon(words);
        var digits = read.FindAll(word => word.Text.Any(char.IsAsciiDigit) || word.Text is "o" or "O");
        if (digits.Count > 0 && digits.TrueForAll(word => word.Text is "o" or "O")) return 0;
        return AuctionParser.ReadNumberFrom(digits) is { HasMissingDigits: false } number ? number.Value : null;
    }

    private static WrittenDate? ReadDate(string text)
    {
        var parts = DateAndTime().Match(text);
        if (!parts.Success) return null;
        int Part(int group) => int.Parse(parts.Groups[group].ValueSpan);
        return new(Part(1), Part(2), Part(3), Part(4), Part(5));
    }

    [GeneratedRegex(@"^([0-9]{2})/([0-9]{2})/([0-9]{4})[^0-9A-Za-z]*([0-9]{2})[:.]([0-9]{2})$")]
    private static partial Regex DateAndTime();
}
