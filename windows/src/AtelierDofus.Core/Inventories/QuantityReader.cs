using System.Globalization;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Inventories;

public static class QuantityReader
{
    private const int SmallestReadableCell = 44;
    private const int Detail = 2;
    private const int Left = 3;
    private const int Top = 6;
    private const int Width = 50 * Detail;
    private const int Height = 16 * Detail;
    private const double FirstDigitDrift = 2.2;
    private const double NextDigitDrift = 1.4;
    private const int NextDigitMargin = 3;
    private const int LowestLine = 5;
    private const int MostDigits = 5;
    private const double LikelyDigit = 0.72;
    private const double PossibleDigit = 0.45;
    private const double LeastLead = 0.08;
    private const double LeastGain = 0.6;
    private const double SuspiciousGain = 0.33;
    private const int LightLevel = 140;
    private const int WhiteLevel = 165;
    private const int MostStrayLight = 14;
    private const int MostStrayWhite = 175;
    private const int NextDigitWidth = 14;
    private const int FirstLine = 4;
    private const int LastLine = 24;

    private readonly record struct Match(double Score, double Gain, QuantityGlyph Glyph, int X, double Lead);

    public static int? Read(PixelImage frame, PixelRect cell)
    {
        if (cell.Width < SmallestReadableCell) return null;
        var scale = (double)cell.Width / CellPicture.Side;
        var pixels = PixelSampler.Sample(frame, cell.X + Left * scale, cell.Y + Top * scale, Width * scale / Detail, Height * scale / Detail, Width, Height);
        var levels = new float[Width * Height];
        for (var index = 0; index < levels.Length; index++) levels[index] = Math.Min(pixels[index * 3], Math.Min(pixels[index * 3 + 1], pixels[index * 3 + 2]));

        var number = "";
        var (pen, drift) = (0.0, FirstDigitDrift);
        while (true)
        {
            var match = BestMatch(levels, pen, drift);
            var isWhite = match.Gain >= LeastGain;
            if (match.Score < PossibleDigit || !isWhite && match.Score < LikelyDigit)
            {
                if (MayHideADigit(levels, (int)Math.Round(pen) + NextDigitMargin, match)) return null;
                break;
            }
            if (match.Score < LikelyDigit || match.Lead < LeastLead || !isWhite || number.Length == MostDigits) return null;
            number += match.Glyph.Digit;
            (pen, drift) = (match.X - match.Glyph.Start + match.Glyph.Advance, NextDigitDrift);
        }
        if (number.Length == 0) return 1;
        return number[0] != '0' && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) ? quantity : null;
    }

    private static bool MayHideADigit(float[] levels, int from, Match next)
    {
        var (light, white) = (0, 0);
        for (var y = FirstLine; y < LastLine; y++)
        {
            for (var x = from; x < Math.Min(Width, from + NextDigitWidth); x++)
            {
                if (levels[y * Width + x] >= LightLevel) light++;
                if (levels[y * Width + x] >= WhiteLevel) white++;
            }
        }
        return white > MostStrayWhite || (next.Gain >= SuspiciousGain || next.Score >= PossibleDigit) && light > MostStrayLight;
    }

    private static Match BestMatch(float[] levels, double pen, double drift)
    {
        var best = default(Match);
        var second = 0.0;
        foreach (var glyph in QuantityGlyph.All)
        {
            var (score, gain, place) = (0.0, 0.0, 0);
            for (var x = Math.Max(0, (int)Math.Ceiling(pen + glyph.Start - drift)); x <= Math.Min(pen + glyph.Start + drift, Width - glyph.Width); x++)
            {
                for (var y = 0; y <= LowestLine; y++)
                {
                    var (seen, amplitude) = glyph.Compare(levels, Width, x, y);
                    if (seen > score) (score, gain, place) = (seen, amplitude, x);
                }
            }
            if (score > best.Score)
            {
                second = best.Score;
                best = new(score, gain, glyph, place, 0);
            }
            else second = Math.Max(second, score);
        }
        return best with { Lead = best.Score - second };
    }
}
