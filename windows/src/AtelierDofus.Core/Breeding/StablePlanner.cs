using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Breeding;

public sealed record StableRequest(MountFamily Family, IReadOnlyList<string> Names, BreedingObjective Objective = BreedingObjective.Genetons, IReadOnlySet<MountColour>? Missing = null, bool AvoidsObtained = true)
{
    public string Fingerprint()
    {
        var aim = Objective == BreedingObjective.Success ? $"{AvoidsObtained} {string.Join(' ', (Missing ?? new HashSet<MountColour>()).Select(colour => colour.Id).Order(StringComparer.Ordinal))}" : "";
        return TextHash.Of($"{Objective}|{aim}|{string.Join(' ', Names.Order(StringComparer.Ordinal))}");
    }
}

public sealed class UnplannableStableException(string message) : Exception(message);

public sealed class StablePlanner
{
    private readonly MountFamily family;
    private readonly BreedingGraph graph;
    private readonly bool[]? missing;
    private readonly List<PlannedMount> mounts = [];
    private readonly List<RejectedName> rejected = [];
    private readonly ColourCounts ownCounts;
    private readonly ColourCounts geneticCounts;
    private readonly StableRequest request;
    private readonly CancellationToken cancellation;
    private readonly Dictionary<(Lineage Male, Lineage Female), MountColour> likelyChildren = [];

    private StablePlanner(StableRequest request, CancellationToken cancellation)
    {
        this.request = request;
        this.cancellation = cancellation;
        family = request.Family;
        graph = family.Graph;
        foreach (var (index, name) in request.Names.Index())
        {
            if (MountNames.Parse(name, family) is { } mount) mounts.Add(new(mount));
            else rejected.Add(new(index, name));
        }
        if (request.Objective == BreedingObjective.Success) missing = [.. family.Colours.Select(colour => colour.Generation >= 2 && request.Missing?.Contains(colour) == true)];
        ownCounts = new(family, mounts, mount => mount.Mount.Colour);
        foreach (var mount in mounts) mount.Genetic = GeneticColour(mount.Mount);
        geneticCounts = new(family, mounts, mount => mount.Genetic);
    }

    public static StablePlan Plan(StableRequest request, CancellationToken cancellation = default)
    {
        var planner = new StablePlanner(request, cancellation);
        if (planner.mounts.Count == 0) throw new UnplannableStableException("Aucune monture lisible : vérifie les noms.");
        if (planner.missing?.Contains(true) == false) throw new UnplannableStableException("Mode succès : aucune couleur à obtenir. Décoche les naissances qui te manquent, ou passe en génétons.");
        return planner.Plan();
    }

    private StablePlan Plan()
    {
        var chance = Offspring.SuccessChance;
        var stock = new[] { geneticCounts.BreedingStock(Sex.Female), geneticCounts.BreedingStock(Sex.Male) };
        var input = new StepInput(graph, chance, stock, mounts.Count, missing, request.AvoidsObtained);
        var decision = StepPlanner.Decide(input, cancellation);
        var (toAdd, note) = decision is null ? ([], "calcul impossible à cette étape") : G1Rebalance.For(input, decision, cancellation);

        var (pairs, unmatched) = PairMounts(decision?.Reproductions ?? []);
        var potions = new SexPotions(graph, stock, missing is null ? null : graph.AncestorsOf(missing), cancellation).Choose([.. pairs.Where(pair => !pair.IsFinal).Select(pair => new PotionAttempt(pair.Target, ChanceOf(pair)))]);
        IReadOnlyList<Pairing> pairings = [.. pairs.Select((pair, index) => new Pairing([pair.Male.Mount.Code, pair.Female.Mount.Code], pair.IsFinal ? null : potions[index], pair.IsFinal, pair.Target.Id, pair.Intended?.Id))];
        var paired = pairings.SelectMany(pairing => pairing.Pair).ToHashSet();
        return new(family.Id, mounts.Count, rejected, pairings, unmatched, toAdd, note, [.. mounts.Where(mount => !paired.Contains(mount.Mount.Code) && IsImpure(mount)).Select(mount => new ImpureMount(mount.Mount.Code, mount.Mount.Colour.Id, [.. mount.Mount.Parents.Select(parent => parent.Id)]))]);
    }

    private static double ChanceOf(PlannedPair pair) => Offspring.Chances(pair.Male.Mount, pair.Female.Mount).First(chance => chance.Colour == pair.Target).Probability;

    private static bool IsImpure(PlannedMount mount) =>
        mount.Mount.Colour.Generation == 1 && mount.Mount.Parents.Any(parent => parent != mount.Mount.Colour) && mount.Genetic == mount.Mount.Colour;

    private MountColour GeneticColour(Mount mount)
    {
        MountColour[] richer = [.. mount.Parents.Where(parent => parent.Generation > mount.Colour.Generation)];
        if (richer is not [var first, var second]) return richer.FirstOrDefault() ?? mount.Colour;
        if (first.Generation != second.Generation) return first.Generation > second.Generation ? first : second;
        var (forFirst, forSecond) = (ownCounts.Of(first, mount.Sex.Other()), ownCounts.Of(second, mount.Sex.Other()));
        if (forFirst != forSecond) return forFirst > forSecond ? first : second;
        return string.CompareOrdinal(first.Id, second.Id) < 0 ? first : second;
    }

    private (List<PlannedPair> Pairs, int Unmatched) PairMounts(IReadOnlyList<PlannedReproduction> reproductions)
    {
        var males = Pools(Sex.Male);
        var females = Pools(Sex.Female);
        List<PlannedPair> pairs = [];
        var unmatched = 0;
        foreach (var reproduction in reproductions.OrderByDescending(GenetonsOf))
        {
            for (var attempt = 0; attempt < reproduction.Attempts; attempt++)
            {
                if (males.GetValueOrDefault(reproduction.Male) is not { Count: > 0 } maleChoices || females.GetValueOrDefault(reproduction.Female) is not { Count: > 0 } femaleChoices)
                {
                    unmatched++;
                    continue;
                }
                var (male, female) = CoupleFor(reproduction.Child, maleChoices, femaleChoices);
                maleChoices.Remove(male);
                femaleChoices.Remove(female);
                pairs.Add(new(male, female, LikelyChild(male, female), reproduction.Child));
            }
        }

        List<PlannedMount> leftovers = [.. males.Values.Concat(females.Values).SelectMany(pool => pool)];
        var rich = PairRichLeftovers(leftovers);
        pairs.AddRange(rich);
        pairs.AddRange(PairLineageEnds(leftovers.Except(rich.SelectMany(pair => new[] { pair.Male, pair.Female }))));
        return (pairs, unmatched);
    }

    private OrderedDictionary<MountColour, List<PlannedMount>> Pools(Sex sex)
    {
        var pools = new OrderedDictionary<MountColour, List<PlannedMount>>();
        foreach (var mount in mounts.Where(mount => mount.Mount.Sex == sex))
        {
            if (!pools.TryGetValue(mount.Genetic, out var pool)) pools.Add(mount.Genetic, pool = []);
            pool.Add(mount);
        }
        return pools;
    }

    private double GenetonsOf(PlannedReproduction reproduction) =>
        Rounding.Whole(reproduction.Attempts * Offspring.SuccessChance * (graph.Genetons(reproduction.Female.Index) + graph.Genetons(reproduction.Male.Index)) * 100) / 100;

    private (PlannedMount Male, PlannedMount Female) CoupleFor(MountColour child, List<PlannedMount> males, List<PlannedMount> females)
    {
        foreach (var male in males.DistinctBy(mount => mount.Lineage))
        {
            foreach (var female in females.DistinctBy(mount => mount.Lineage))
            {
                if (LikelyChild(male, female) == child) return (male, female);
            }
        }
        return (males[0], females[0]);
    }

    private MountColour LikelyChild(PlannedMount male, PlannedMount female)
    {
        if (likelyChildren.TryGetValue((male.Lineage, female.Lineage), out var known)) return known;
        return likelyChildren[(male.Lineage, female.Lineage)] = Offspring.LikelyChild(male.Mount, female.Mount);
    }

    private List<PlannedPair> PairRichLeftovers(List<PlannedMount> leftovers)
    {
        List<PlannedMount> plain = [.. leftovers.Where(mount => !mount.IsRich).OrderBy(mount => mount.Genetic.Generation)];
        List<PlannedPair> pairs = [];
        foreach (var mount in leftovers.Where(mount => mount.IsRich).OrderByDescending(mount => mount.Genetic.Generation))
        {
            bool HasRecipeWith(PlannedMount partner) => family.ChildOf(mount.Genetic, partner.Genetic) is not null;
            List<PlannedMount> candidates =
            [
                .. plain.Where(partner => partner.Mount.Sex != mount.Mount.Sex
                    && partner.Genetic.Generation <= mount.Genetic.Generation
                    && (HasRecipeWith(partner) || partner.Genetic.Generation == 1 || IsSurplus(partner))),
            ];
            if ((candidates.FirstOrDefault(HasRecipeWith) ?? candidates.FirstOrDefault()) is not { } chosen) continue;
            plain.Remove(chosen);
            var (male, female) = mount.Mount.Sex == Sex.Male ? (mount, chosen) : (chosen, mount);
            pairs.Add(new(male, female, LikelyChild(male, female)));
        }
        return pairs;
    }

    private bool IsSurplus(PlannedMount mount) => ownCounts.Of(mount.Genetic, mount.Mount.Sex) > ownCounts.Of(mount.Genetic, mount.Mount.Sex.Other());

    private IEnumerable<PlannedPair> PairLineageEnds(IEnumerable<PlannedMount> leftovers)
    {
        var parents = family.Colours.SelectMany(colour => colour.Recipes).SelectMany(recipe => new[] { recipe.First, recipe.Second }).ToHashSet();
        return leftovers
            .Where(mount => !parents.Contains(mount.Genetic))
            .GroupBy(mount => mount.Genetic.Generation)
            .OrderByDescending(group => group.Key)
            .SelectMany(group => group.Where(mount => mount.Mount.Sex == Sex.Male).Zip(group.Where(mount => mount.Mount.Sex == Sex.Female)))
            .Select(couple => new PlannedPair(couple.First, couple.Second, LikelyChild(couple.First, couple.Second), IsFinal: true));
    }

    private sealed record Lineage(MountColour Colour, MountColour? FirstParent, MountColour? SecondParent)
    {
        public static Lineage Of(Mount mount)
        {
            MountColour[] parents = [.. mount.Parents.OrderBy(parent => parent.Index)];
            return new(mount.Colour, parents.ElementAtOrDefault(0), parents.ElementAtOrDefault(1));
        }
    }

    private sealed class PlannedMount(Mount mount)
    {
        public Mount Mount { get; } = mount;
        public Lineage Lineage { get; } = Lineage.Of(mount);
        public MountColour Genetic { get; set; } = mount.Colour;
        public bool IsRich => Genetic.Generation > Mount.Colour.Generation;
    }

    private sealed record PlannedPair(PlannedMount Male, PlannedMount Female, MountColour Target, MountColour? Intended = null, bool IsFinal = false);

    private sealed class ColourCounts
    {
        private readonly MountFamily family;
        private readonly int[][] counts;

        public ColourCounts(MountFamily family, IEnumerable<PlannedMount> mounts, Func<PlannedMount, MountColour> colourOf)
        {
            this.family = family;
            counts = [new int[family.Colours.Count], new int[family.Colours.Count]];
            foreach (var mount in mounts) counts[(int)mount.Mount.Sex][colourOf(mount).Index]++;
        }

        public int Of(MountColour colour, Sex sex) => counts[(int)sex][colour.Index];

        public double[] BreedingStock(Sex sex) => [.. family.Colours.Select(colour => family.Graph.IsExit[colour.Index] ? 0.0 : Of(colour, sex))];
    }
}
