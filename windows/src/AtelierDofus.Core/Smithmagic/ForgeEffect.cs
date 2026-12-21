using System.Text.RegularExpressions;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Smithmagic;

public sealed partial record ForgeEffect(int Characteristic, string Label, bool Percent)
{
    private const double UnitMismatch = 0.2;
    private const double FarthestLabel = 0.25;

    private static readonly (ForgeEffect Effect, string Key)[] Known = [.. GameData.Load<ForgeEffect>("forge-effects.json").Select(effect => (effect, KeyOf(effect.Label)))];

    public static ForgeEffect? Match(string label, bool percent)
    {
        var key = KeyOf(label);
        if (key.Length == 0) return null;
        var (best, bestScore) = (Known[0].Effect, double.PositiveInfinity);
        foreach (var candidate in Known)
        {
            var distance = (double)EditDistance.Between(key, candidate.Key) / Math.Max(key.Length, candidate.Key.Length);
            var score = distance + (candidate.Effect.Percent == percent ? 0 : UnitMismatch);
            if (score < bestScore) (best, bestScore) = (candidate.Effect, score);
        }
        return bestScore <= FarthestLabel ? best : null;
    }

    private static string KeyOf(string label) =>
        string.Join(' ', NotLetters().Replace(GameText.Normalize(label), " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => word is not ("aux" or "d"))
            .Select(word => word.EndsWith('s') ? word[..^1] : word));

    [GeneratedRegex("[^a-z ]+")]
    private static partial Regex NotLetters();
}
