using System.Text.RegularExpressions;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Items;

public readonly record struct NameAttempt(string Pattern, bool Prefix);

public static partial class NamePatterns
{
    private const string WordSeparator = "[^a-z0-9œæ]*";

    public static string Market(string name) => string.Join(WordSeparator, WordsOf(name).Select(LigaturePattern));

    public static string Misread(string name) => string.Join(WordSeparator, WordsOf(name).Select(MisreadWordPattern));

    public static IReadOnlyList<NameAttempt> ForOcrName(string name)
    {
        var truncated = TruncationMark().IsMatch(name);
        var text = TruncationMark().Replace(name, "");
        var withoutLastWord = LastWord().Replace(text, "");

        var spellings = new List<(string Text, bool Prefix)> { (text, truncated) };
        if (truncated && withoutLastWord.Trim().Length > 0) spellings.Add((withoutLastWord, true));
        spellings.Add((text, true));

        return [.. spellings
            .SelectMany(spelling => new[] { new NameAttempt(Market(spelling.Text), spelling.Prefix), new NameAttempt(Misread(spelling.Text), spelling.Prefix) })
            .Where(attempt => attempt.Pattern.Length > 0)
            .Distinct()];
    }

    private static IEnumerable<string> WordsOf(string name) => Word().Matches(GameText.Normalize(name)).Select(match => match.Value);

    private static string LigaturePattern(string word) => AeLigature().Replace(OeLigature().Replace(word, "(?:oe|œ)"), "(?:ae|æ)");

    private static string MisreadWordPattern(string word)
    {
        var pattern = LigaturePattern(word);
        if (InitialReadFromOe().IsMatch(word)) pattern = LeadingCeCOrG().Replace(pattern, "(?:oe|œ|$1)", 1);
        return pattern.Replace("rn", "(?:rn|m)");
    }

    [GeneratedRegex("[a-z0-9œæ]+")]
    private static partial Regex Word();

    [GeneratedRegex("oe|œ")]
    private static partial Regex OeLigature();

    [GeneratedRegex("ae|æ")]
    private static partial Regex AeLigature();

    [GeneratedRegex("^(?:ce|c|g)[a-z]")]
    private static partial Regex InitialReadFromOe();

    [GeneratedRegex("^(ce|c|g)")]
    private static partial Regex LeadingCeCOrG();

    [GeneratedRegex(@"\s*(?:\.{2,}|…)\s*$")]
    private static partial Regex TruncationMark();

    [GeneratedRegex(@"\s*\S+$")]
    private static partial Regex LastWord();
}
