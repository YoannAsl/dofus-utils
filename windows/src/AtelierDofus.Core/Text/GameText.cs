using System.Globalization;
using System.Text;

namespace AtelierDofus.Core.Text;

public static class GameText
{
    public static string Normalize(string? value) => StripMarks((value ?? "").Normalize(NormalizationForm.FormD)).ToLowerInvariant();

    public static string NormalizeOcr(string value)
    {
        var plain = StripMarks(value.ToLowerInvariant().Normalize(NormalizationForm.FormKD));
        return string.Join(' ', plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string StripMarks(string decomposed)
    {
        var kept = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark) kept.Append(character);
        }
        return kept.ToString();
    }
}
