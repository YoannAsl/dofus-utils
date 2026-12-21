using System.Globalization;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Smithmagic;

namespace AtelierDofus.Core.Items;

public readonly record struct ReadEffect(int Characteristic, long Value, bool Percent);

public sealed partial record ItemCapture(string Name, int? Level, IReadOnlyList<ReadEffect> Effects)
{
    private const int FewestNameLetters = 3;

    public static ItemCapture Read(IEnumerable<string> lines)
    {
        var name = "";
        int? level = null;
        var effects = new List<ReadEffect>();
        foreach (var line in lines)
        {
            if (ReadLine(line.Trim()) is { } effect)
            {
                if (!effects.Any(known => known.Characteristic == effect.Characteristic && Math.Sign(known.Value) == Math.Sign(effect.Value))) effects.Add(effect);
                continue;
            }
            if (level is null && LevelText().Match(line) is { Success: true } found) level = int.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture);
            if (name.Length == 0 && effects.Count == 0) name = ReadName(line);
        }
        return new(name, level, effects);
    }

    private static ReadEffect? ReadLine(string line) => ReadEffectText(line) ?? (Icon().IsMatch(line) ? ReadEffectText(Icon().Replace(line, "")) : null);

    private static ReadEffect? ReadEffectText(string text)
    {
        var match = EffectLine().Match(text);
        if (!match.Success) return null;
        var effect = ForgeEffect.Match(Range().Replace(match.Groups["label"].Value, ""), match.Groups["percent"].Length > 0);
        var digits = string.Concat(match.Groups["digits"].Value.Select(Digit).Where(char.IsAsciiDigit));
        if (effect is null || !long.TryParse(digits, CultureInfo.InvariantCulture, out var value)) return null;
        return new(effect.Characteristic, match.Groups["sign"].Value is "" or "+" ? value : -value, effect.Percent);
    }

    private static string ReadName(string line)
    {
        var name = TrailingMarks().Replace(LevelText().Replace(line, "", 1), "").Trim();
        return name.Count(char.IsLetter) >= FewestNameLetters ? name : "";
    }

    private static char Digit(char read) => read switch
    {
        'I' or 'l' or '|' => '1',
        'O' or 'o' => '0',
        'S' => '5',
        'B' => '8',
        _ => read,
    };

    [GeneratedRegex(@"^(?<sign>[+\-−–]?)\s*(?<digits>[0-9IlO|oSB]{1,3}(?:\s[0-9]{3})+|[0-9IlO|oSB]+)\s*(?<percent>%?)\s+(?<label>[^0-9].*)\z")]
    private static partial Regex EffectLine();

    [GeneratedRegex(@"^\S{1,2}\s+")]
    private static partial Regex Icon();

    [GeneratedRegex(@"[[(]?\s*[-−–]?[0-9].*\z")]
    private static partial Regex Range();

    [GeneratedRegex(@"(?<![A-Za-z0-9_])niv(?:eau|\.)?\s*:?\s*([0-9]{1,3})(?![A-Za-z0-9_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LevelText();

    [GeneratedRegex(@"[\s\-–—·|]+\z")]
    private static partial Regex TrailingMarks();
}
