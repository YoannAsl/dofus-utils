namespace AtelierDofus.Core.Breeding;

public sealed record OffspringChance(MountColour Colour, bool IsTarget, double Probability);

public sealed record BirthOutcome(IReadOnlyList<string> Labels, MountColour Colour, string NameSuffix, double Probability)
{
    public string NameOf(Sex sex) => $"{sex.Letter()}{NameSuffix}";
}

public static class Offspring
{
    private const double LeastShownChance = 0.01;
    private const int ParentLevels = 80;
    private const int OwnWeight = 5;
    private const int ParentWeight = 3;
    private const double SolidBonus = 4.5;
    private const int LastGenerationWithBonus = 7;

    public static double SuccessChance { get; } = (30 + 0.15 * ParentLevels) / 100;

    public static IReadOnlyList<OffspringChance> Chances(Mount father, Mount mother)
    {
        var fatherWeights = GeneticWeights(father);
        var motherWeights = GeneticWeights(mother);
        var (fatherTotal, motherTotal) = (fatherWeights.Sum(entry => entry.Weight), motherWeights.Sum(entry => entry.Weight));
        var scores = new OrderedDictionary<MountColour, double>();
        void Add(MountColour colour, double score) => scores[colour] = scores.GetValueOrDefault(colour) + score;

        foreach (var (first, firstWeight) in fatherWeights)
        {
            foreach (var (second, secondWeight) in motherWeights)
            {
                if (father.Family.ChildOf(first, second) is { } child) Add(child, firstWeight * secondWeight);
            }
        }
        foreach (var (colour, weight) in fatherWeights) Add(colour, weight * motherTotal);
        foreach (var (colour, weight) in motherWeights) Add(colour, weight * fatherTotal);

        var topGeneration = scores.Keys.Max(colour => colour.Generation);
        bool IsTarget(MountColour colour) => colour.Generation == topGeneration;
        var targetScore = scores.Where(entry => IsTarget(entry.Key)).Sum(entry => entry.Value);
        var otherScore = scores.Where(entry => !IsTarget(entry.Key)).Sum(entry => entry.Value);

        return
        [
            .. scores
                .Select(entry => IsTarget(entry.Key)
                    ? new OffspringChance(entry.Key, true, (otherScore > 0 ? SuccessChance : 1) * (entry.Value / targetScore))
                    : new OffspringChance(entry.Key, false, (1 - SuccessChance) * (entry.Value / otherScore)))
                .OrderByDescending(chance => chance.IsTarget)
                .ThenByDescending(chance => chance.Probability)
                .ThenBy(chance => chance.Colour.Id, StringComparer.Ordinal),
        ];
    }

    public static MountColour LikelyChild(Mount father, Mount mother) => Chances(father, mother)[0].Colour;

    public static IReadOnlyList<BirthOutcome> Outcomes(Mount father, Mount mother)
    {
        var chances = Chances(father, mother);
        var labels = new OrderedDictionary<MountColour, List<string>>();
        void Add(string label, MountColour colour)
        {
            if (labels.TryGetValue(colour, out var known)) known.Add(label);
            else labels.Add(colour, [label]);
        }

        Add("Réussie", chances[0].Colour);
        Add("Comme le père", father.Colour);
        Add("Comme la mère", mother.Colour);
        foreach (var chance in chances.Where(chance => chance.Probability >= LeastShownChance && !labels.ContainsKey(chance.Colour)).ToList()) Add(chance.IsTarget ? "Réussie aussi" : "Grand-parent", chance.Colour);
        return [.. labels.Select(entry => new BirthOutcome(entry.Value, entry.Key, MountFamily.GameType(entry.Key) + father.Type + mother.Type, chances.First(chance => chance.Colour == entry.Key).Probability))];
    }

    private static List<(MountColour Colour, double Weight)> GeneticWeights(Mount mount) =>
        [WeightOf(mount.Colour, OwnWeight), .. mount.Parents.Select(parent => WeightOf(parent, ParentWeight))];

    private static (MountColour, double) WeightOf(MountColour colour, int weight) =>
        (colour, weight * (colour.IsSolid && colour.Generation <= LastGenerationWithBonus ? SolidBonus : 1));
}
