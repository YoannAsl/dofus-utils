using System.Text;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.Breeding;

public enum ParentSide
{
    Left,
    Right,
}

public sealed record BirthSighting(string Child, int? Generation, string LeftParent, string RightParent, Sex? Sex, ParentSide? Father, int Card = 0, int Litter = 0)
{
    public bool ShowsSameCardAs(BirthSighting other) => (Child, LeftParent, RightParent) == (other.Child, other.LeftParent, other.RightParent);
}

public static partial class BirthScreen
{
    private const double SureShare = 0.01;
    private const int FewestIconPixels = 4;

    public static IReadOnlyList<BirthSighting> Read(OcrDocument document, PixelImage frame)
    {
        var lines = document.Lines.Where(line => line.Words.Count > 0).ToList();
        if (lines.FirstOrDefault(line => Plain(line.Text).Contains("obtenu", StringComparison.Ordinal)) is not { Box: var anchor }) return [];
        var unit = anchor.Height > 0 ? anchor.Height : 1;
        var cards = BabyCards(lines, anchor, unit);
        if (cards.Count == 0) return [];

        var reach = 2 * anchor.Width;
        bool IsLeft(OcrBox box) => box.Right < anchor.X && box.CenterX > anchor.X - reach;
        bool IsRight(OcrBox box) => box.X > anchor.Right && box.CenterX < anchor.Right + reach;
        string ParentOn(Func<OcrBox, bool> side) => Join(lines.Where(line => side(line.Box) && line.Box.CenterY >= anchor.Y - 4 * unit && line.Box.CenterY <= anchor.Bottom + 0.5 * unit && !IsGenerationLabel(line.Text) && !line.Text.Any(char.IsDigit)));
        Sex? SexOn(Func<OcrBox, bool> side) => lines
            .Where(line => side(line.Box) && IsGenerationLabel(line.Text) && line.Box.CenterY >= anchor.Y - 6 * unit && line.Box.CenterY <= anchor.Bottom)
            .OrderBy(line => Math.Abs(line.Box.CenterY - anchor.CenterY))
            .Select(line => ParentSex(frame, line.Box, unit))
            .FirstOrDefault();

        var (left, right) = (ParentOn(IsLeft), ParentOn(IsRight));
        var father = FatherSide(SexOn(IsLeft), SexOn(IsRight));
        return [.. cards.Select(card => new BirthSighting(card.Child, card.Generation, left, right, BabySex(frame, card.Label, unit), father))];
    }

    public static bool IsGenerationLabel(string text) => GenerationLabel().IsMatch(Plain(text));

    private static List<(string Child, int? Generation, OcrBox Label)> BabyCards(List<OcrLine> lines, OcrBox anchor, double unit)
    {
        var (first, last) = (anchor.X - 0.3 * anchor.Width, anchor.Right + 0.3 * anchor.Width);
        bool IsInCards(OcrBox box) => first <= box.CenterX && box.CenterX <= last;
        var labels = lines.Where(line => IsGenerationLabel(line.Text) && line.Box.Y > anchor.Bottom && IsInCards(line.Box)).ToList();
        if (labels.Count == 0) return [];
        var top = labels.Min(line => line.Box.Y);
        labels = [.. labels.Where(line => line.Box.Y <= top + unit).OrderBy(line => line.Box.X)];

        List<(string, int?, OcrBox)> cards = [];
        foreach (var label in labels)
        {
            var child = Join(lines.Where(line => IsInCards(line.Box)
                && labels.MinBy(other => Math.Abs(other.Box.CenterX - line.Box.CenterX)) == label
                && line.Box.Y >= label.Box.Bottom - 1
                && line.Box.Y <= label.Box.Bottom + 4 * unit
                && !ExperienceOrNumber().IsMatch(Plain(line.Text))));
            if (child.Length > 0) cards.Add((child, Digits().Matches(label.Text).LastOrDefault() is { } digits && int.TryParse(digits.Value, out var generation) ? generation : null, label.Box));
        }
        return cards;
    }

    private static ParentSide? FatherSide(Sex? left, Sex? right)
    {
        if ((left == Sex.Male || right == Sex.Female) && left != Sex.Female && right != Sex.Male) return ParentSide.Left;
        if ((right == Sex.Male || left == Sex.Female) && right != Sex.Female && left != Sex.Male) return ParentSide.Right;
        return null;
    }

    private static Sex? BabySex(PixelImage frame, OcrBox label, double unit) =>
        IconSex(frame, label.CenterX + 2.3 * unit, label.Y - 12 * unit, label.CenterX + 6.8 * unit, label.Y - 8.5 * unit, 0.36, 0.15);

    private static Sex? ParentSex(PixelImage frame, OcrBox label, double unit) =>
        IconSex(frame, label.CenterX + 2.8 * unit, label.Y - 7 * unit, label.CenterX + 5 * unit, label.Y - 5 * unit, 0.2, 0.3);

    private static Sex? IconSex(PixelImage frame, double left, double top, double right, double bottom, double leastValue, double leastSaturation)
    {
        var icon = PixelRect.FromEdges((int)left, (int)top, (int)right, (int)bottom);
        var visible = icon.Intersect(frame.Bounds);
        var (females, males) = (0, 0);
        for (var y = visible.Y; y < visible.Bottom; y++)
        {
            foreach (var pixel in frame.Row(y).Slice(visible.X, visible.Width))
            {
                var hue = HueOf(pixel, leastValue, leastSaturation);
                if (hue is >= 280 or <= 15) females++;
                else if (hue is >= 170 and <= 232) males++;
            }
        }
        if (Math.Max(females, males) < Math.Max(FewestIconPixels, icon.Area * SureShare)) return null;
        return females >= 2 * males ? Sex.Female : males >= 2 * females ? Sex.Male : null;
    }

    private static double? HueOf(uint pixel, double leastValue, double leastSaturation)
    {
        double red = pixel >> 16 & 0xFF, green = pixel >> 8 & 0xFF, blue = pixel & 0xFF;
        var highest = Math.Max(red, Math.Max(green, blue));
        var spread = highest - Math.Min(red, Math.Min(green, blue));
        if (highest / 255 < leastValue || spread == 0 || spread / highest < leastSaturation) return null;
        var sector = red == highest ? (green - blue) / spread : green == highest ? 2 + (blue - red) / spread : 4 + (red - green) / spread;
        return (sector * 60 + 360) % 360;
    }

    private static string Join(IEnumerable<OcrLine> lines) => string.Join(' ', lines.OrderBy(line => line.Box.Y).ThenBy(line => line.Box.X).Select(line => line.Text.Trim())).Trim();

    private static string Plain(string text) => Spaces().Replace(string.Concat(text.Normalize(NormalizationForm.FormKD).Where(char.IsAscii)), " ").Trim().ToLowerInvariant();

    [GeneratedRegex(@"^(?:[cg][eo]n(?:s\b|(?![a-z]))|[a-z]{3}\s*[.,]\s*\w?\z)")]
    private static partial Regex GenerationLabel();

    [GeneratedRegex(@"xp|\d")]
    private static partial Regex ExperienceOrNumber();

    [GeneratedRegex(@"[0-9]+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
