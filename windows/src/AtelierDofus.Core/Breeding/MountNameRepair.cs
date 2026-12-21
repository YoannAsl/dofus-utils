using System.Text;
using System.Text.RegularExpressions;

namespace AtelierDofus.Core.Breeding;

public static partial class MountNameRepair
{
    private const string Ellipsis = "…";
    private const double MostExpensive = 2;
    private const double ClearLead = 0.5;
    private const double LookalikeCost = 0.5;
    private const double SplitGlyphCost = 0.3;
    private const int ReadingsKept = 3;
    private const int ShortestName = 7;
    private const int LongestName = 17;

    private static readonly string[] Lookalikes = ["ODQ", "ILJT", "UV", "EF", "MN", "BE", "SZ", "CG", "AR"];
    private static readonly Dictionary<char, char> DigitLookalikes = new() { ['0'] = 'O', ['1'] = 'I', ['|'] = 'I', ['!'] = 'I', ['5'] = 'S', ['8'] = 'B', ['2'] = 'Z', ['6'] = 'G' };
    private static readonly Dictionary<string, char> SplitGlyphs = new() { ["IJ"] = 'U', ["LJ"] = 'U', ["II"] = 'U', ["LI"] = 'U', ["RN"] = 'M', ["CL"] = 'D' };

    private sealed record Reading(double Cost, string Name);

    public static string? Repair(string read, MountFamily family)
    {
        if (MountNames.Parse(read, family) is { } exact) return exact.Code;
        var (letters, isCut) = LettersOf(read);
        if (letters.Length is < ShortestName or > LongestName) return null;
        var clean = isCut ? MountNames.Complete(letters + Ellipsis, family)?.Code : MountNames.Parse(letters, family)?.Code;
        return clean ?? Align(letters, family, isCut);
    }

    internal static int LetterCount(string read) => LettersOf(read).Letters.Length;

    private static (string Letters, bool IsCut) LettersOf(string read)
    {
        var letters = new StringBuilder();
        foreach (var character in read.Normalize(NormalizationForm.FormD).ToUpperInvariant())
        {
            var letter = DigitLookalikes.GetValueOrDefault(character, character);
            if (letter is >= 'A' and <= 'Z') letters.Append(letter);
        }
        return (letters.ToString(), Cut().IsMatch(read));
    }

    private static string? Align(string letters, MountFamily family, bool isCut)
    {
        IReadOnlyList<string>[] segments = [["M", "F"], family.Types, [.. family.Types, MountNames.Wild + MountNames.Wild, MountNames.Wild], family.Types];
        var best = Enumerable.Range(0, segments.Length + 1).Select(_ => Enumerable.Range(0, letters.Length + 1).Select(_ => new List<Reading>()).ToArray()).ToArray();
        best[0][0].Add(new(0, ""));
        for (var segment = 0; segment < segments.Length; segment++)
        {
            for (var start = 0; start <= letters.Length; start++)
            {
                if (best[segment][start].Count == 0) continue;
                foreach (var code in segments[segment])
                {
                    var next = segment == 2 && code.StartsWith(MountNames.Wild, StringComparison.Ordinal) ? segments.Length : segment + 1;
                    for (var end = start + Math.Max(0, code.Length - 2); end <= Math.Min(letters.Length, start + code.Length + 2); end++)
                    {
                        var cost = CostOf(letters.AsSpan(start, end - start), code);
                        if (cost > MostExpensive) continue;
                        foreach (var reading in best[segment][start])
                        {
                            if (reading.Cost + cost <= MostExpensive) Keep(best[next][end], new(reading.Cost + cost, reading.Name + code));
                        }
                    }
                }
            }
        }

        IEnumerable<Reading> finished = best[^1][^1];
        if (isCut) finished = finished.Concat(best[3][^1].Select(reading => reading with { Name = reading.Name + reading.Name[1..5] }));
        var valid = finished
            .Select(reading => (reading.Cost, reading.Name, Mount: MountNames.Parse(reading.Name, family)))
            .Where(reading => reading.Mount is not null)
            .OrderBy(reading => reading.Cost)
            .ToList();
        if (valid.Count == 0) return null;
        var plausible = valid.Where(reading => reading.Cost - valid[0].Cost < ClearLead).Select(reading => IdentityOf(reading.Mount!)).Distinct();
        return plausible.Count() == 1 ? valid[0].Name : null;
    }

    private static void Keep(List<Reading> kept, Reading reading)
    {
        if (kept.Any(known => known.Name == reading.Name && known.Cost <= reading.Cost)) return;
        var position = kept.FindIndex(known => known.Cost > reading.Cost);
        kept.Insert(position < 0 ? kept.Count : position, reading);
        if (kept.Count > ReadingsKept) kept.RemoveAt(ReadingsKept);
    }

    private static string IdentityOf(Mount mount) => $"{mount.Sex}|{mount.Colour.Id}|{string.Join(',', mount.Parents.Select(parent => parent.Id).Order(StringComparer.Ordinal))}";

    private static double CostOf(ReadOnlySpan<char> read, string expected)
    {
        Span<double> beforePrevious = stackalloc double[expected.Length + 1];
        Span<double> previous = stackalloc double[expected.Length + 1];
        Span<double> current = stackalloc double[expected.Length + 1];
        beforePrevious.Clear();
        for (var j = 0; j <= expected.Length; j++) previous[j] = j;
        for (var i = 1; i <= read.Length; i++)
        {
            char? joined = i >= 2 && SplitGlyphs.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(read.Slice(i - 2, 2), out var glyph) ? glyph : null;
            current[0] = i;
            for (var j = 1; j <= expected.Length; j++)
            {
                var cost = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + SubstitutionCost(read[i - 1], expected[j - 1]));
                current[j] = joined == expected[j - 1] ? Math.Min(cost, beforePrevious[j - 1] + SplitGlyphCost) : cost;
            }
            previous.CopyTo(beforePrevious);
            current.CopyTo(previous);
        }
        return previous[^1];
    }

    private static double SubstitutionCost(char read, char expected) =>
        read == expected ? 0 : Lookalikes.Any(group => group.Contains(read) && group.Contains(expected)) ? LookalikeCost : 1;

    [GeneratedRegex(@"(…|\.{2,})\s*\z")]
    private static partial Regex Cut();
}
