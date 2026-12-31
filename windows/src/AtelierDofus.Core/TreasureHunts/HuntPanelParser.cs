using System.Text.RegularExpressions;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.TreasureHunts;

internal sealed record HuntHeading(OcrBox Box, double Scale);

public static partial class HuntPanelParser
{
    private const double HeadingWidth = 110.5;
    private const double StepWidth = 33;
    private const double SpaceBetweenWords = 10;
    private const double RowReach = 14;
    private const double FirstRow = 34;
    private const double SubtitlePitch = 21;
    private const double LeftmostBadge = 100;
    private const double LongestName = 117;
    private const double Marker = 168;

    public static (PixelRect Area, double Scale)? FindArea(OcrDocument rough)
    {
        if (FindHeading(rough) is { } heading) return AreaBelow(heading.Box.X - 48 * heading.Scale, heading.Box.Y, heading.Scale);
        var step = rough.Lines.SelectMany(line => line.Words).FirstOrDefault(word => IsInCapitals(word.Text) && GameText.NormalizeOcr(word.Text) == "etape");
        return step is null ? null : AreaBelow(step.Box.X, step.Box.Y - 21 * step.Box.Width / StepWidth, step.Box.Width / StepWidth);
    }

    public static PixelRect AreaToReadAgain(PixelRect panel, double scale) =>
        PixelRect.FromEdges((int)(panel.X - 30 * scale), (int)(panel.Y - 4 * scale), (int)(panel.Right + 60 * scale), (int)(panel.Y + 430 * scale));

    public static HuntReading? Parse(OcrDocument document, PixelImage frame, PixelRect area)
    {
        if (FindHeading(document) is not { } heading) return null;
        var scale = heading.Scale;
        var lines = document.Lines.Where(line => line.Box.Y > heading.Box.Y).OrderBy(line => line.Box.Y).ToList();
        var start = FindStart(lines);
        var step = lines.Select(line => (line.Box, Match: StepPattern().Match(GameText.NormalizeOcr(line.Text)))).FirstOrDefault(line => line.Match.Success);
        if (start is null) return step.Match is null && !lines.Exists(line => GameText.NormalizeOcr(line.Text).StartsWith("etape", StringComparison.Ordinal)) ? null : new(area, null, HuntProblem.StartUnread, ShowsOnlyThePanel: false);

        var left = start.Box.X;
        var below = lines.Where(line => line.Box.Y > start.Box.Bottom).ToList();
        var attempts = below.Where(line => Math.Abs(line.Box.X - left) < 60 * scale).Select(line => (line.Box, Match: AttemptsPattern().Match(GameText.NormalizeOcr(line.Text)))).FirstOrDefault(line => line.Match.Success);
        var fight = below.SelectMany(line => line.Words).FirstOrDefault(word => IsInCapitals(word.Text) && GameText.NormalizeOcr(word.Text) == "combat" && word.Box.X > left + LeftmostBadge * scale && word.Box.X < left + Marker * scale);
        if (attempts.Match is null && fight is null) return new(area, null, HuntProblem.AttemptsUnread, ShowsOnlyThePanel: false);
        var footer = attempts.Match is null ? fight!.Box : attempts.Box;
        var region = PixelRect.FromEdges((int)(left - 30 * scale), (int)(heading.Box.Y - 8 * scale), (int)(left + 200 * scale), (int)(footer.Bottom + 12 * scale)).Intersect(frame.Bounds);
        if (step.Match is null) return new(region, null, HuntProblem.StepUnread);
        if (ReadStart(lines, start, frame, scale) is not { } position) return new(region, null, HuntProblem.StartUnread);
        var icons = HuntArrow.FindIn(frame, PixelRect.FromEdges((int)(left - 20 * scale), (int)(start.Box.Y + FirstRow * scale), (int)(left - 2 * scale), (int)(footer.Y - 6 * scale)), scale);
        if (ReadRows(lines, icons, start, footer, frame, scale) is not { } rows || rows.Count == 0 != (fight is not null)) return new(region, null, HuntProblem.LinesUnread);

        var panel = new HuntPanel(NumberIn(step.Match, 1), NumberIn(step.Match, 2), position, rows, attempts.Match is null ? null : NumberIn(attempts.Match, 1), HasHiddenClues(icons, left, footer, frame, scale));
        return panel.Step >= 1 && panel.Step <= panel.Steps ? new(region, panel, null) : new(region, null, HuntProblem.StepUnread);
    }

    private static HuntHeading? FindHeading(OcrDocument document)
    {
        foreach (var line in document.Lines)
        {
            foreach (var (first, second) in line.Words.Zip(line.Words.Skip(1)))
            {
                if (!IsInCapitals(first.Text) || !IsInCapitals(second.Text)) continue;
                if (EditDistance.Between(GameText.NormalizeOcr(first.Text), "chasse") > 1 || EditDistance.Between(GameText.NormalizeOcr(second.Text), "legendaire") > 2) continue;
                var box = OcrBox.Union([first.Box, second.Box]);
                return new(box, box.Width / HeadingWidth);
            }
        }
        return null;
    }

    private static (PixelRect Area, double Scale) AreaBelow(double left, double top, double scale) =>
        (PixelRect.FromEdges((int)(left - 60 * scale), (int)(top - 10 * scale), (int)(left + 260 * scale), (int)(top + 420 * scale)), scale);

    public static PixelRect? FindStartWithoutPosition(OcrDocument document)
    {
        if (FindHeading(document) is not { } heading || FindStart(document.Lines) is not { } start || WordsAfter(document.Lines, start, heading.Scale).Count > 0) return null;
        return PixelRect.FromEdges((int)(start.Box.X - 6 * heading.Scale), (int)(start.Box.Y - 5 * heading.Scale), (int)(start.Box.X + 120 * heading.Scale), (int)(start.Box.Bottom + 6 * heading.Scale));
    }

    private static OcrWord? FindStart(IEnumerable<OcrLine> lines) =>
        lines.SelectMany(line => line.Words).FirstOrDefault(word => EditDistance.Between(GameText.NormalizeOcr(word.Text), "depart") <= 1);

    private static List<OcrWord> WordsAfter(IEnumerable<OcrLine> lines, OcrWord start, double scale) =>
        [.. lines.SelectMany(line => line.Words).Where(word => word.Box.X > start.Box.Right - 3 * scale && word != start && Math.Abs(word.Box.CenterY - start.Box.CenterY) < 7 * scale).OrderBy(word => word.Box.X)];

    private static MapPosition? ReadStart(List<OcrLine> lines, OcrWord start, PixelImage frame, double scale)
    {
        var after = WordsAfter(lines, start, scale);
        if (after.Count == 0) return null;
        var area = PixelRect.FromEdges((int)(start.Box.Right + 1), (int)(start.Box.Y - 2 * scale), (int)(after[^1].Box.Right + 5 * scale), (int)(start.Box.Bottom + 2 * scale));
        return WrittenPosition.Read(string.Concat(after.Select(word => word.Text)), frame, area);
    }

    private static List<HuntLine>? ReadRows(List<OcrLine> lines, IReadOnlyList<HuntIcon> icons, OcrWord start, OcrBox footer, PixelImage frame, double scale)
    {
        var left = start.Box.X;
        var words = lines.SelectMany(line => line.Words).Where(word => word.Box.CenterY > start.Box.Bottom && word.Box.Bottom < footer.Y && word.Box.X > left - 3 * scale && word.Box.X < left + 200 * scale).ToList();
        words = WithoutSubtitle(words, start, frame, scale);
        if (icons.Count == 0) return words.Count == 0 ? [] : null;

        var rows = icons.Select(_ => new List<OcrWord>()).ToList();
        var end = icons[^1].CenterY + RowReach * scale;
        foreach (var word in words)
        {
            var nearest = icons.Index().MinBy(icon => Math.Abs(icon.Item.CenterY - word.Box.CenterY));
            if (Math.Abs(nearest.Item.CenterY - word.Box.CenterY) <= RowReach * scale) rows[nearest.Index].Add(word);
            else if (word.Box.CenterY < end) return null;
        }

        var read = icons.Zip(rows, (icon, row) => ReadRow(icon, row, left, frame, scale)).ToList();
        return read.TrueForAll(line => line is not null) ? [.. read.Select(line => line!)] : null;
    }

    private static bool HasHiddenClues(IReadOnlyList<HuntIcon> icons, double left, OcrBox footer, PixelImage frame, double scale)
    {
        const int visibleInk = 70;
        if (icons.Count == 0) return false;
        var pixels = new PanelPixels(frame, PixelRect.FromEdges((int)(left - scale), (int)(icons[^1].CenterY + RowReach * scale), (int)(left + 20 * scale), (int)(footer.Y - 8 * scale)));
        return PanelPixels.Runs(pixels.Area.Height, y => Enumerable.Range(0, pixels.Area.Width).Any(x => pixels.LightAt(x, y) - pixels.Background > visibleInk)).Any(run => run.End - run.Start > 4 * scale);
    }

    private static List<OcrWord> WithoutSubtitle(List<OcrWord> words, OcrWord start, PixelImage frame, double scale)
    {
        var bottom = start.Box.CenterY;
        var kept = new List<OcrWord>();
        foreach (var word in words.OrderBy(word => word.Box.CenterY))
        {
            var continues = word.Box.CenterY - bottom <= SubtitlePitch * scale && IsYellow(word.Box, frame);
            if (continues) bottom = Math.Max(bottom, word.Box.CenterY - 4 * scale);
            else kept.Add(word);
        }
        return kept;
    }

    private static HuntLine? ReadRow(HuntIcon icon, List<OcrWord> row, double left, PixelImage frame, double scale)
    {
        if (ReadMarker(icon, left, frame, scale) is not { } marker) return null;
        var name = new List<string>();
        var status = "";
        foreach (var line in LinesOf(row, scale))
        {
            var kept = 0;
            var badge = line.FindIndex(word => IsMostlyInCapitals(word.Text) && EditDistance.Between(GameText.NormalizeOcr(word.Text), "encours") <= 1);
            if (badge < 0) badge = line.FindIndex(word => IsMostlyInCapitals(word.Text) && word.Box.X > left + LeftmostBadge * scale);
            if (badge >= 0) status += string.Concat(line.Skip(badge).Where(word => word.Box.X < left + (Marker - 2) * scale).Select(word => ItemNameIndex.KeyOf(word.Text)));
            for (var at = 0; at < (badge < 0 ? line.Count : badge); at++)
            {
                if (at > 0 && line[at].Box.X - line[at - 1].Box.Right > SpaceBetweenWords * scale) break;
                if (line[at].Box.X >= left + Marker * scale) break;
                name.Add(line[at].Text);
                kept++;
            }
            if (kept > 0 && HasUnreadText(line[kept - 1].Box, badge < 0 ? left + LongestName * scale : line[badge].Box.X - 6 * scale, frame, scale)) return null;
        }
        return name.Count == 0 ? null : new([string.Join(' ', name)], icon.Direction, marker, status.Length == 0 ? null : StatusFrom(status));
    }

    private static bool HasUnreadText(OcrBox lastWord, double end, PixelImage frame, double scale)
    {
        const int visibleInk = 70;
        var pixels = new PanelPixels(frame, PixelRect.FromEdges((int)(lastWord.Right + 3 * scale), (int)lastWord.Y, (int)end, (int)lastWord.Bottom));
        return !pixels.Area.IsEmpty && Enumerable.Range(0, pixels.Area.Width).Count(x => Enumerable.Range(0, pixels.Area.Height).Any(y => pixels.LightAt(x, y) - pixels.Background > visibleInk)) > 3 * scale;
    }

    private static HuntStatus StatusFrom(string status) =>
        EditDistance.Between(status, "valide") <= 1 ? HuntStatus.Validated
        : EditDistance.Between(status, "encours") <= 3 || EditDistance.Between(status, "cours") <= 2 ? HuntStatus.UnderWay
        : HuntStatus.Unknown;

    private static HuntMarker? ReadMarker(HuntIcon icon, double left, PixelImage frame, double scale)
    {
        const int leastLight = 85, whitest = 40, leastColour = 70, leastInk = 16;
        var area = PixelRect.FromEdges((int)(left + Marker * scale), (int)(icon.CenterY - 9 * scale), (int)(left + 190 * scale), (int)(icon.CenterY + 9 * scale)).Intersect(frame.Bounds);
        int white = 0, coloured = 0, yellow = 0, blueInk = 0;
        for (var y = area.Y; y < area.Bottom; y++)
        {
            foreach (var pixel in frame.Row(y).Slice(area.X, area.Width))
            {
                var (red, green, blue) = ((int)(pixel >> 16 & 0xFF), (int)(pixel >> 8 & 0xFF), (int)(pixel & 0xFF));
                var (strongest, weakest) = (Math.Max(red, Math.Max(green, blue)), Math.Min(red, Math.Min(green, blue)));
                if (strongest - weakest >= leastColour && strongest >= 2 * leastLight)
                {
                    coloured++;
                    if (Math.Abs(red - 246) < 45 && Math.Abs(green - 196) < 30 && blue < 130) yellow++;
                    if (Math.Abs(red - 121) < 45 && Math.Abs(green - 196) < 30 && Math.Abs(blue - 228) < 30) blueInk++;
                }
                else if (strongest - weakest <= whitest && weakest >= 2 * leastLight)
                {
                    white++;
                }
            }
        }
        if (white + coloured < leastInk * scale * scale) return null;
        if (white > 4 * coloured) return HuntMarker.White;
        if (coloured <= 4 * white) return null;
        return yellow * 5 > coloured * 3 ? HuntMarker.Yellow : blueInk * 5 > coloured * 3 ? HuntMarker.Blue : HuntMarker.OtherColour;
    }

    private static List<List<OcrWord>> LinesOf(List<OcrWord> words, double scale)
    {
        var lines = new List<List<OcrWord>>();
        foreach (var word in words.OrderBy(word => word.Box.CenterY))
        {
            if (lines.Count > 0 && word.Box.CenterY - lines[^1].Average(other => other.Box.CenterY) < 5 * scale) lines[^1].Add(word);
            else lines.Add([word]);
        }
        return [.. lines.Select(line => line.OrderBy(word => word.Box.X).ToList())];
    }

    private static bool IsYellow(OcrBox box, PixelImage frame)
    {
        const int brightInk = 120, yellowness = 60;
        var area = PixelRect.FromEdges((int)box.X, (int)box.Y, (int)box.Right, (int)box.Bottom).Intersect(frame.Bounds);
        int ink = 0, yellow = 0;
        for (var y = area.Y; y < area.Bottom; y++)
        {
            foreach (var pixel in frame.Row(y).Slice(area.X, area.Width))
            {
                var (red, green, blue) = ((int)(pixel >> 16 & 0xFF), (int)(pixel >> 8 & 0xFF), (int)(pixel & 0xFF));
                if (PixelImage.Luminance(red, green, blue) < brightInk) continue;
                ink++;
                if (Math.Min(red, green) - blue > yellowness) yellow++;
            }
        }
        return ink > 0 && yellow * 2 > ink;
    }

    private static bool IsInCapitals(string text) => text.Any(char.IsUpper) && !text.Any(char.IsLower);

    private static bool IsMostlyInCapitals(string text) => text.Count(char.IsUpper) * 2 > text.Length;

    private static int NumberIn(Match match, int group) => int.Parse(match.Groups[group].Value.Replace('l', '1').Replace('i', '1').Replace('o', '0').Replace('s', '5'), System.Globalization.CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^etape\W{0,4}([\dlis]{1,2})\s*/\s*([\dlis]{1,2})$")]
    private static partial Regex StepPattern();

    [GeneratedRegex(@"^([\dlio])\s*essais?\s*restants?$")]
    private static partial Regex AttemptsPattern();
}
