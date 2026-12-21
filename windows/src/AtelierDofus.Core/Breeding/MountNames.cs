using System.Text.Json;
using System.Text.RegularExpressions;

namespace AtelierDofus.Core.Breeding;

public sealed record NameCorrection(string From, string To);

public sealed record MountListReading(IReadOnlyList<string> Codes, IReadOnlyList<NameCorrection> Completed, IReadOnlyList<string> Refused, IReadOnlyList<string> Unreadable)
{
    public static MountListReading Empty { get; } = new([], [], [], []);
}

public static partial class MountNames
{
    public const string Wild = "SAUV";
    public const int Length = 13;
    private const int LengthWithoutSecondParent = 9;

    public static Mount? Parse(string name, MountFamily family)
    {
        if (NamePattern().Match(name.Trim().ToUpperInvariant()) is not { Success: true } match) return null;
        var (sex, type, parents) = (match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value);
        if (family.ColourOfType(type) is not { } colour) return null;
        var isWild = parents is Wild or Wild + Wild;
        MountColour?[] parentColours = isWild ? [] : [family.ColourOfType(parents[..4]), family.ColourOfType(parents[4..])];
        if (parentColours.Contains(null)) return null;
        return new(family, $"{sex}{type}{(isWild ? Wild + Wild : parents)}", sex == "F" ? Sex.Female : Sex.Male, colour, type, parentColours!);
    }

    public static string GameName(Sex sex, MountColour colour, IReadOnlyList<MountColour> parents) =>
        $"{sex.Letter()}{MountFamily.GameType(colour)}{(parents.Count == 0 ? Wild + Wild : string.Concat(parents.Select(MountFamily.GameType)))}";

    public static (string Code, bool IsCompleted)? Complete(string raw, MountFamily family)
    {
        var upper = raw.Trim().ToUpperInvariant();
        var isCut = Cut().IsMatch(upper);
        var code = Spaces().Replace(Cut().Replace(upper, ""), "");
        if (Parse(code, family) is not null) return (code, false);
        if (code.Length is < LengthWithoutSecondParent or >= Length || (!isCut && code.Length == LengthWithoutSecondParent)) return null;
        var head = code[..LengthWithoutSecondParent];
        if (!NameStart().IsMatch(head)) return null;
        var completed = head + head[1..5];
        return Parse(completed, family) is null ? null : (completed, true);
    }

    public static MountListReading ReadDraft(string draft, MountFamily family)
    {
        var text = draft.Trim();
        return text is ['[' or '{' or '`', ..] ? ReadList(text, family) : ReadEntries(Separators().Split(text), [], family);
    }

    public static MountListReading ReadList(string text, MountFamily family)
    {
        var body = CodeFence().Replace(text, "").Trim();
        if (body.Length == 0) return MountListReading.Empty;
        if (EntriesFromJson(body) is { } parsed) return ReadEntries(parsed.Entries, parsed.Unreadable, family);
        return ReadEntries(TokenSeparators().Split(body).Where(token => NameStart().IsMatch(token.ToUpperInvariant())), [], family);
    }

    private static (IReadOnlyList<string> Entries, IReadOnlyList<string> Unreadable)? EntriesFromJson(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind switch
            {
                JsonValueKind.Array => (TextsOf(json.RootElement), []),
                JsonValueKind.Object => (ListIn(json.RootElement, "mounts"), ListIn(json.RootElement, "illisibles")),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IReadOnlyList<string> ListIn(JsonElement owner, string property) =>
        owner.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array ? TextsOf(list) : [];

    private static List<string> TextsOf(JsonElement list) => [.. list.EnumerateArray().Select(entry => entry.ToString()).Where(entry => entry.Length > 0)];

    private static MountListReading ReadEntries(IEnumerable<string> entries, IReadOnlyList<string> unreadable, MountFamily family)
    {
        List<string> codes = [];
        List<NameCorrection> completed = [];
        List<string> refused = [];
        foreach (var raw in entries.Select(entry => entry.Trim()).Where(entry => entry.Length > 0))
        {
            if (Complete(raw, family) is not var (code, isCompleted))
            {
                refused.Add(raw);
                continue;
            }
            codes.Add(code);
            if (isCompleted) completed.Add(new(raw, code));
        }
        return new(codes, completed, refused, unreadable);
    }

    [GeneratedRegex(@"^([MF])([A-Z]{4})(SAUV|[A-Z]{8})\z")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"(…|\.{2,})\s*\z")]
    private static partial Regex Cut();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex("^[MF][A-Z]{8}")]
    private static partial Regex NameStart();

    [GeneratedRegex(@"[\s,;]+")]
    private static partial Regex Separators();

    [GeneratedRegex("""[\s,;"'[\]{}:]+""")]
    private static partial Regex TokenSeparators();

    [GeneratedRegex(@"^```[a-zA-Z]*\s*|```\s*\z")]
    private static partial Regex CodeFence();
}
