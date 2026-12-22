using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Breeding;

internal sealed record ServedPartner(int Partner, int Child, double Count);

internal sealed record CraftedPartner(int Node, int Count, Recipe Recipe, int Attempts, IReadOnlyList<ServedPartner> Partners);

internal sealed class G1Need(int node, Sex sex, int count, IReadOnlyList<ServedPartner> partners)
{
    public int Node { get; } = node;
    public Sex Sex { get; } = sex;
    public int Count { get; private set; } = count;
    public IReadOnlyList<ServedPartner> Partners { get; } = partners;
    public List<(int Crafted, int Count)> ForCrafting { get; } = [];

    public void AddForCrafting(int crafted, int count)
    {
        Count += count;
        ForCrafting.Add((crafted, count));
    }
}

internal sealed record IdleMounts(int Node, Sex Sex, int Count, IReadOnlyList<int> Needs);

internal sealed record StableDiagnosis(IReadOnlyList<G1Need> Needs, IReadOnlyList<CraftedPartner> Crafted, int Unlocked, int IdleNow, IReadOnlyList<IdleMounts> StillIdle)
{
    private const int CraftingSteps = 2;
    private const double UseReward = 1000;
    private const double Unlimited = 1e6;

    public static StableDiagnosis Of(StepInput input, CancellationToken cancellation)
    {
        var (graph, stock) = (input.Graph, input.Stock);
        var useful = input.Missing is { } missing ? graph.AncestorsOf(missing) : null;
        Operation[] operations = [.. graph.Operations.Where(operation => (useful is null || useful[operation.Child]) && !graph.IsExit[operation.Female] && !graph.IsExit[operation.Male])];
        var gates = CraftableFromCaptures(graph);
        var matching = new Matching(graph, stock, operations, gates, cancellation);
        var alone = matching.Solve(withG1: false);
        var helped = matching.Solve(withG1: true);

        var needs = new OrderedDictionary<(int Node, Sex Sex), G1Need>();
        foreach (var node in graph.Bases)
        {
            foreach (var sex in Sexes.Both)
            {
                var count = (int)Rounding.Whole(helped.Extra[(int)sex][node]);
                if (count > 0) needs.Add((node, sex), new(node, sex, count, helped.ServedBy(node, sex)));
            }
        }
        var crafted = Craft(input, gates, helped, needs);

        var idleNow = 0.0;
        List<IdleMounts> stillIdle = [];
        for (var node = 0; node < graph.Count; node++)
        {
            if (graph.IsExit[node]) continue;
            foreach (var sex in Sexes.Both)
            {
                idleNow += stock[(int)sex][node] - alone.Employed[(int)sex][node];
                var count = (int)Rounding.Whole(stock[(int)sex][node] - helped.Employed[(int)sex][node]);
                if (count <= 0) continue;
                var partners = PartnersToBreed(graph, useful, gates, node, sex);
                if (partners.Count > 0) stillIdle.Add(new(node, sex, count, partners));
            }
        }
        return new([.. needs.Values], crafted, (int)Rounding.Whole(helped.EmployedCount - alone.EmployedCount), (int)Rounding.Whole(idleNow), [.. stillIdle.OrderByDescending(entry => entry.Count)]);
    }

    private static OrderedDictionary<int, Recipe> CraftableFromCaptures(BreedingGraph graph)
    {
        var gates = new OrderedDictionary<int, Recipe>();
        foreach (var recipe in graph.Recipes)
        {
            if (graph.Generation(recipe.First) == 1 && graph.Generation(recipe.Second) == 1 && !graph.IsExit[recipe.Child] && graph.Generation(recipe.Child) >= 2) gates.TryAdd(recipe.Child, recipe);
        }
        return gates;
    }

    private static List<CraftedPartner> Craft(StepInput input, OrderedDictionary<int, Recipe> gates, MatchedStable helped, OrderedDictionary<(int, Sex), G1Need> needs)
    {
        var needed = new[] { new int[input.Graph.Count], new int[input.Graph.Count] };
        var survival = Enumerable.Range(0, CraftingSteps).Sum(step => Math.Pow(1 - input.Chance / 2, step));
        List<CraftedPartner> crafted = [];
        foreach (var (gate, recipe) in gates)
        {
            var count = (int)Rounding.Whole(helped.Extra[0][gate] + helped.Extra[1][gate]);
            if (count <= 0) continue;
            var attempts = (int)Math.Ceiling(count / (input.Chance * survival) - 1e-9);
            crafted.Add(new(gate, count, recipe, attempts, [.. helped.ServedBy(gate, Sex.Female).Concat(helped.ServedBy(gate, Sex.Male)).OrderByDescending(entry => entry.Count)]));
            needed[(int)Sex.Female][recipe.First] += (attempts + 1) / 2;
            needed[(int)Sex.Male][recipe.Second] += (attempts + 1) / 2;
            needed[(int)Sex.Male][recipe.First] += attempts / 2;
            needed[(int)Sex.Female][recipe.Second] += attempts / 2;
        }
        foreach (var gate in crafted)
        {
            foreach (var parent in new[] { gate.Recipe.First, gate.Recipe.Second }.Distinct())
            {
                foreach (var sex in Sexes.Both)
                {
                    var free = Math.Max(0, input.Stock[(int)sex][parent] - helped.Employed[(int)sex][parent]);
                    var lacking = (int)Math.Max(0, Rounding.Whole(needed[(int)sex][parent] - free));
                    needed[(int)sex][parent] = 0;
                    if (lacking <= 0) continue;
                    if (!needs.TryGetValue((parent, sex), out var need)) needs.Add((parent, sex), need = new(parent, sex, 0, []));
                    need.AddForCrafting(gate.Node, lacking);
                }
            }
        }
        return crafted;
    }

    private static IReadOnlyList<int> PartnersToBreed(BreedingGraph graph, bool[]? useful, OrderedDictionary<int, Recipe> gates, int node, Sex sex) =>
    [
        .. graph.Operations
            .Where(operation => (useful is null || useful[operation.Child]) && (sex == Sex.Female ? operation.Female : operation.Male) == node)
            .Select(operation => sex == Sex.Female ? operation.Male : operation.Female)
            .Where(partner => graph.Generation(partner) != 1 && !graph.IsExit[partner] && !gates.ContainsKey(partner))
            .Distinct(),
    ];

    private sealed record MatchedStable(double[][] Employed, double[][] Extra, Dictionary<(int, Sex), List<ServedPartner>> Served)
    {
        public double EmployedCount => Employed[0].Sum() + Employed[1].Sum();

        public IReadOnlyList<ServedPartner> ServedBy(int node, Sex sex) => Served.TryGetValue((node, sex), out var partners) ? [.. partners.OrderByDescending(entry => entry.Count)] : [];
    }

    private sealed class Matching(BreedingGraph graph, double[][] stock, Operation[] operations, OrderedDictionary<int, Recipe> gates, CancellationToken cancellation)
    {
        private const double CapturePrice = 1;
        private const double CraftPrice = 20;

        private readonly int[] helpers = [.. graph.Bases, .. gates.Keys];

        public MatchedStable Solve(bool withG1)
        {
            var count = graph.Count;
            var (source, sink) = (2 * count + 2 * helpers.Length, 2 * count + 2 * helpers.Length + 1);
            var flow = new FlowGraph(sink + 1);
            var solved = new MatchedStable([new double[count], new double[count]], [new double[count], new double[count]], []);
            List<(int Edge, Action<double> Record)> edges = [];
            void Connect(int from, int to, double capacity, double cost, Action<double> record) => edges.Add((flow.AddEdge(from, to, capacity, cost), record));

            for (var node = 0; node < count; node++)
            {
                var reward = -(UseReward + graph.Generation(node));
                if (stock[0][node] > 0) flow.AddEdge(source, node, stock[0][node], reward);
                if (stock[1][node] > 0) flow.AddEdge(count + node, sink, stock[1][node], reward);
            }
            foreach (var (index, node) in withG1 ? helpers.Index() : [])
            {
                var price = index < graph.Bases.Count ? CapturePrice : CraftPrice;
                var (female, male) = (2 * count + index, 2 * count + helpers.Length + index);
                Connect(source, female, Unlimited, price, amount => solved.Extra[0][node] += amount);
                Connect(male, sink, Unlimited, price, amount => solved.Extra[1][node] += amount);
                foreach (var operation in operations.Where(operation => operation.Female == node)) Connect(female, count + operation.Male, Unlimited, 0, amount => Serve(node, Sex.Female, operation.Male, operation.Child, amount));
                foreach (var operation in operations.Where(operation => operation.Male == node)) Connect(operation.Female, male, Unlimited, 0, amount => Serve(node, Sex.Male, operation.Female, operation.Child, amount));
            }
            foreach (var operation in operations)
            {
                Connect(operation.Female, count + operation.Male, Unlimited, 0, amount =>
                {
                    solved.Employed[0][operation.Female] += amount;
                    solved.Employed[1][operation.Male] += amount;
                });
            }
            flow.Augment(source, sink, cost => cost < 0, 20_000, 0, NegativeCycle.Throws, cancellation);
            foreach (var (edge, record) in edges)
            {
                if (flow.FlowOn(edge) is > 0 and var amount) record(amount);
            }
            return solved;

            void Serve(int node, Sex sex, int partner, int child, double amount)
            {
                solved.Employed[(int)sex.Other()][partner] += amount;
                if (!solved.Served.TryGetValue((node, sex), out var partners)) solved.Served.Add((node, sex), partners = []);
                partners.Add(new(partner, child, amount));
            }
        }
    }
}
