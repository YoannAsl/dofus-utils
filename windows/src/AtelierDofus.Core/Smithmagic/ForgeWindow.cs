using System.Globalization;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Smithmagic;

public sealed partial class ForgeWindow
{
    private const double LargestRowGap = 2.5;
    private const double HistoryWidth = 0.75;
    private const double LeastUppercase = 0.8;

    private readonly IReadOnlyList<OcrLine> lines;
    private readonly OcrBox min;
    private readonly OcrBox max;
    private readonly OcrBox effects;
    private readonly OcrBox? modif;
    private readonly double unit;

    private ForgeWindow(IReadOnlyList<OcrLine> lines, OcrBox min, OcrBox max, OcrBox effects, OcrBox? modif)
    {
        this.lines = lines;
        this.min = min;
        this.max = max;
        this.effects = effects;
        this.modif = modif;
        unit = min.Height;
    }

    public double MinX => min.X;

    public StockTable? Stocks => modif is { } header ? new(min.X, header.X, header.X - min.X) : null;

    private OcrLine? Reliquat => lines.Where(line => GameText.NormalizeOcr(line.Text).StartsWith("reliquat", StringComparison.Ordinal) && line.Box.Bottom < min.Y).MaxBy(line => line.Box.Y);

    private OcrLine? Item => lines.Where(line => line.Box.Right < min.X && Math.Abs(line.Box.CenterY - min.CenterY) < unit && IsItemTitle(line.Text)).MaxBy(line => line.Box.Right);

    private OcrLine? Bottom => lines.FirstOrDefault(line => GameText.NormalizeOcr(line.Text).Contains("vider", StringComparison.Ordinal) && line.Box.Y > min.Bottom);

    public static ForgeWindow? Find(OcrDocument document)
    {
        var words = document.Lines.SelectMany(line => line.Words).Select(word => (word.Box, Text: GameText.NormalizeOcr(word.Text))).ToList();
        foreach (var low in words.Where(word => word.Text == "min").Select(word => word.Box))
        {
            OcrBox? NextHeader(double after, Func<string, bool> matches) => words
                .Where(word => Math.Abs(word.Box.CenterY - low.CenterY) < low.Height && word.Box.X > low.Right && word.Box.X > after && matches(word.Text))
                .Select(word => (OcrBox?)word.Box)
                .MinBy(box => box!.Value.X);

            if (NextHeader(low.Right, text => text == "max") is not { } high) continue;
            if (NextHeader(high.Right, text => text.StartsWith("effet", StringComparison.Ordinal) || text.StartsWith("carac", StringComparison.Ordinal)) is not { } effects) continue;
            return new(document.Lines, low, high, effects, NextHeader(effects.Right, text => text.StartsWith("modif", StringComparison.Ordinal)));
        }
        return null;
    }

    public PixelRect? RegionIn(PixelRect frame)
    {
        if (modif is not { } header) return null;
        var left = Math.Min(Item?.Box.X - unit ?? double.PositiveInfinity, min.X - HistoryWidth * (header.X - min.X));
        var top = (Reliquat?.Box.Y ?? min.Y - 4 * unit) - unit;
        var right = header.X - 0.2 * unit;
        return PixelRect.FromEdges(
            Math.Max(0, (int)left),
            Math.Max(0, (int)top),
            Math.Min(frame.Width, (int)right + 1),
            Bottom is { } bottom ? Math.Min(frame.Height, (int)(bottom.Box.Bottom + unit) + 1) : frame.Height);
    }

    public ForgeReading Read(Func<IReadOnlyList<double>, IReadOnlyList<IReadOnlyList<int?>>>? readStocks = null)
    {
        var rows = TableRows(ReadRows());
        var read = rows.ConvertAll(row => row.Row);
        if (readStocks is not null) read = [.. read.Zip(readStocks(rows.ConvertAll(row => row.CenterY)), (row, stock) => row with { Stock = stock })];
        return new(Item?.Text.Trim() ?? "", ReadReliquat(Reliquat), read);
    }

    public static int? ParseNumber(string text)
    {
        var cleaned = FixDigits(text.Trim()).TrimEnd('%');
        return WholeNumber().IsMatch(cleaned) && int.TryParse(cleaned, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    public static (int? Value, bool IsPercent, string Label)? ParseEffect(string text)
    {
        var tokens = StuckPercent().Replace(text, "% ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (var index = tokens.Length - 2; index >= 0; index--)
        {
            if (!NumberToken().IsMatch(tokens[index])) continue;
            var isPercentApart = tokens[index + 1] == "%";
            var label = tokens[(index + (isPercentApart ? 2 : 1))..];
            if (label.Length > 0 && char.IsLetter(label[0][0])) return (ParseNumber(tokens[index]), isPercentApart || tokens[index].EndsWith('%'), string.Join(' ', label));
        }
        return null;
    }

    private List<(double CenterY, ForgeRow Row)> ReadRows()
    {
        var spacing = max.CenterX - min.CenterX;
        var minMaxSplit = (min.CenterX + max.CenterX) / 2;
        var effectsStart = effects.X - 0.4 * unit;
        var top = min.Bottom + 0.3 * unit;
        var floor = Bottom?.Box.Y ?? double.PositiveInfinity;
        var left = min.CenterX - 0.6 * spacing;
        var right = modif?.X ?? double.PositiveInfinity;

        var rows = new List<List<OcrWord>>();
        foreach (var word in lines.SelectMany(line => line.Words).Where(word => word.Box.CenterY > top && word.Box.CenterY < floor && word.Box.CenterX > left && word.Box.CenterX < right).OrderBy(word => word.Box.CenterY))
        {
            if (rows.Count > 0 && word.Box.CenterY - rows[^1][0].Box.CenterY < 0.6 * unit) rows[^1].Add(word);
            else rows.Add([word]);
        }

        var read = new List<(double, ForgeRow)>();
        foreach (var row in rows)
        {
            var words = row.OrderBy(word => word.Box.X).ToList();
            var text = string.Join(' ', words.Where(word => word.Box.CenterX >= effectsStart).Select(word => word.Text));
            if (ParseEffect(text) is not var (value, isPercent, label)) continue;
            var low = string.Concat(words.Where(word => word.Box.CenterX < minMaxSplit).Select(word => word.Text));
            var high = string.Concat(words.Where(word => word.Box.CenterX >= minMaxSplit && word.Box.CenterX < effectsStart).Select(word => word.Text));
            read.Add((row[0].Box.CenterY, new(ParseNumber(low), ParseNumber(high), value, isPercent, label, text)));
        }
        return read;
    }

    private static List<(double CenterY, ForgeRow Row)> TableRows(List<(double CenterY, ForgeRow Row)> rows)
    {
        if (rows.Count < 3) return rows;
        var gaps = rows.Zip(rows.Skip(1), (above, below) => below.CenterY - above.CenterY).ToList();
        var spacing = gaps.Order().ElementAt(gaps.Count / 2);
        var end = gaps.FindIndex(gap => gap > LargestRowGap * spacing);
        return end < 0 ? rows : rows.GetRange(0, end + 1);
    }

    private static double? ReadReliquat(OcrLine? line)
    {
        if (line is null) return null;
        var colon = line.Text.IndexOf(':');
        var text = colon >= 0 && colon + 1 < line.Text.Length ? line.Text[(colon + 1)..] : line.Text;
        var match = ReliquatValue().Match(FixDigits(text));
        return match.Success ? double.Parse(match.Value.Replace(',', '.'), CultureInfo.InvariantCulture) : null;
    }

    private static bool IsItemTitle(string text)
    {
        var letters = text.Where(char.IsLetter).ToList();
        return letters.Count > 2 && letters.Count(char.IsUpper) >= LeastUppercase * letters.Count;
    }

    private static string FixDigits(string text) => string.Concat(text.Select(character => character switch
    {
        'I' or 'l' or '|' => '1',
        'O' or 'o' => '0',
        'S' => '5',
        'B' => '8',
        '−' or '–' => '-',
        _ => character,
    }));

    [GeneratedRegex("^-?[0-9]+$")]
    private static partial Regex WholeNumber();

    [GeneratedRegex(@"^[-−–]?[0-9IlO|oSB]+%?$")]
    private static partial Regex NumberToken();

    [GeneratedRegex(@"%(?=\S)")]
    private static partial Regex StuckPercent();

    [GeneratedRegex(@"-?[0-9]+(?:[.,][0-9]+)?")]
    private static partial Regex ReliquatValue();
}
