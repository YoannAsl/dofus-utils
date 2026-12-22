namespace AtelierDofus.Core.Breeding;

internal sealed record PotionAttempt(MountColour? Child, double Chance);

internal sealed class SexPotions(BreedingGraph graph, double[][] stock, bool[]? useful, CancellationToken cancellation)
{
    private const double LeastGain = 0.1;

    private readonly IReadOnlyList<int>[] partners = PartnersOf(graph, useful);

    public Sex?[] Choose(IReadOnlyList<PotionAttempt> attempts)
    {
        var potions = new Sex?[attempts.Count];
        foreach (var group in attempts.Index().Where(entry => entry.Item is { Child: not null, Chance: > 0 }).GroupBy(entry => entry.Item.Child!.Index))
        {
            int[] indices = [.. group.Select(entry => entry.Index)];
            var slots = new[] { FreePartners(group.Key, Sex.Female, indices.Length), FreePartners(group.Key, Sex.Male, indices.Length) };
            if (slots.All(double.IsPositiveInfinity)) continue;
            foreach (var index in indices.OrderByDescending(index => attempts[index].Chance).ThenBy(index => index))
            {
                var without = Stranded();
                var (femaleValue, maleValue) = (With(Sex.Female), With(Sex.Male));
                var (sex, value) = maleValue < femaleValue ? (Sex.Male, maleValue) : (Sex.Female, femaleValue);
                potions[index] = without - value >= LeastGain ? sex : null;

                double With(Sex sex)
                {
                    potions[index] = sex;
                    return Stranded();
                }
            }

            double Stranded() => Sexes.Both.Sum(sex => ExpectedOverflow(indices.Select(index => potions[index] is not { } potion ? attempts[index].Chance / 2 : potion == sex ? attempts[index].Chance : 0), slots[(int)sex]));
        }
        return potions;
    }

    private static IReadOnlyList<int>[] PartnersOf(BreedingGraph graph, bool[]? useful)
    {
        var partners = Enumerable.Range(0, graph.Count).Select(_ => new List<int>()).ToArray();
        foreach (var (first, second, child) in graph.Recipes)
        {
            if (useful is not null && !useful[child]) continue;
            if (!partners[first].Contains(second)) partners[first].Add(second);
            if (!partners[second].Contains(first)) partners[second].Add(first);
        }
        return partners;
    }

    private double FreePartners(int child, Sex sex, int extra)
    {
        bool IsBase(int node) => graph.Generation(node) == 1;
        bool PairsWithBase(int node) => IsBase(node) || partners[node].Any(IsBase);
        if (PairsWithBase(child)) return double.PositiveInfinity;

        var count = graph.Count;
        var (source, sink) = (2 * count, 2 * count + 1);
        var flow = new FlowGraph(2 * count + 2);
        bool IsLeftOut(int node) => IsBase(node) || graph.IsExit[node];
        for (var node = 0; node < count; node++)
        {
            if (IsLeftOut(node)) continue;
            if (stock[(int)Sex.Female][node] > 0) flow.AddEdge(source, node, stock[(int)Sex.Female][node], 0);
            if (stock[(int)Sex.Male][node] > 0) flow.AddEdge(count + node, sink, stock[(int)Sex.Male][node], 0);
        }
        for (var node = 0; node < count; node++)
        {
            if (IsLeftOut(node)) continue;
            foreach (var partner in partners[node])
            {
                if (!IsLeftOut(partner) && !(PairsWithBase(node) && PairsWithBase(partner))) flow.AddEdge(node, count + partner, double.PositiveInfinity, 0);
            }
        }
        Fill();
        var added = sex == Sex.Female ? flow.AddEdge(source, child, extra, 0) : flow.AddEdge(count + child, sink, extra, 0);
        Fill();
        return flow.FlowOn(added);

        void Fill() => flow.Augment(source, sink, double.IsFinite, 100_000, 0, NegativeCycle.Stops, cancellation);
    }

    private static double ExpectedOverflow(IEnumerable<double> chances, double slots)
    {
        if (double.IsPositiveInfinity(slots)) return 0;
        double[] distribution = [1];
        foreach (var chance in chances)
        {
            if (chance <= 0) continue;
            var next = new double[distribution.Length + 1];
            foreach (var (births, probability) in distribution.Index())
            {
                next[births] += probability * (1 - chance);
                next[births + 1] += probability * chance;
            }
            distribution = next;
        }
        return distribution.Index().Sum(entry => entry.Item * Math.Max(0, entry.Index - slots));
    }
}
