using System.Text;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Breeding;

public sealed class UnreadableBirthException(string message) : Exception(message);

public sealed record BirthReading(MountColour Child, Sex? Sex, MountColour Father, MountColour Mother, string NameSuffix, int? Pairing)
{
    private const double LeastSimilarity = 0.75;
    private const int ShortestWord = 3;

    public string NameOf(Sex sex) => $"{sex.Letter()}{NameSuffix}";

    public static BirthReading Of(BirthSighting birth, MountFamily family, IReadOnlyList<Pairing> pairings, IReadOnlySet<int> done, int? active)
    {
        if (ColourIn(birth.Child, family, birth.Generation) is not { } child) throw new UnreadableBirthException($"couleur du petit illisible (« {birth.Child} »)");
        if (ColourIn(birth.LeftParent, family) is not { } left || ColourIn(birth.RightParent, family) is not { } right)
        {
            throw new UnreadableBirthException($"couleur d’un parent illisible (« {birth.LeftParent} », « {birth.RightParent} »)");
        }

        var (father, mother) = birth.Father == ParentSide.Right ? (right, left) : (left, right);
        var candidates = pairings
            .Select((pairing, index) => (Index: index, Male: MountNames.Parse(pairing.Male, family), Female: MountNames.Parse(pairing.Female, family)))
            .Where(couple => (couple.Male?.Colour, couple.Female?.Colour) is var colours && (colours == (left, right) || colours == (right, left)))
            .ToList();
        var oriented = birth.Father is null ? [] : candidates.Where(couple => couple.Male!.Colour == father).ToList();
        var pool = oriented.Count > 0 ? oriented : candidates;
        var open = pool.Where(couple => !done.Contains(couple.Index)).ToList();
        if (pool.Count == 0) return new(child, birth.Sex, father, mother, string.Concat(new[] { child, father, mother }.Select(MountFamily.GameType)), null);

        var match = open.Where(couple => couple.Index == active).Concat(open).Concat(pool).First();
        return new(child, birth.Sex, match.Male!.Colour, match.Female!.Colour, MountFamily.GameType(child) + match.Male.Type + match.Female.Type, match.Index);
    }

    public static MountColour? ColourIn(string text, MountFamily family, int? generation = null)
    {
        var read = LettersOf(text);
        if (read.Length == 0) return null;
        var isGenerationRead = generation is > 0;
        var (best, bestScore) = ((MountColour?)null, double.NegativeInfinity);
        foreach (var colour in family.Colours.Where(colour => !isGenerationRead || colour.Generation == generation))
        {
            foreach (var spelling in SpellingsOf(colour))
            {
                var score = 1 - (double)EditDistance.Between(read, spelling) / Math.Max(read.Length, spelling.Length);
                if (score > bestScore) (best, bestScore) = (colour, score);
            }
        }
        if (bestScore >= LeastSimilarity) return best;
        return isGenerationRead ? ColourIn(text, family) : null;
    }

    private static string[] SpellingsOf(MountColour colour)
    {
        if (colour.IsSolid || colour.Recipes.Count == 0) return [LettersOf(colour.Label)];
        var (first, second) = (LettersOf(colour.Recipes[0].First.Label), LettersOf(colour.Recipes[0].Second.Label));
        return [first + second, second + first];
    }

    private static string LettersOf(string text)
    {
        var plain = string.Concat(text.Normalize(NormalizationForm.FormD).Where(letter => letter is < '\u0300' or > '\u036F')).ToLowerInvariant();
        var words = string.Concat(plain.Select(letter => char.IsAsciiLetterLower(letter) ? letter : ' ')).Split(' ');
        return string.Concat(words.Where(word => word.Length >= ShortestWord));
    }
}
