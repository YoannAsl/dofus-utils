namespace AtelierDofus.Core.Breeding;

internal static class TerminalValues
{
    private const double IterationDiscount = 0.5;
    private const double Settled = 1e-9;
    private const double ProgressSettled = 1e-10;
    private const int GenetonSweeps = 500;
    private const int ProgressSweeps = 300;

    public static double[]? FromLinearProgram(BreedingGraph graph, double chance, double[] weights, double genetonScale, double[]? childReward, CancellationToken cancellation)
    {
        var rowOf = new int[graph.Count];
        Array.Fill(rowOf, -1);
        List<double> rhs = [];
        for (var node = 0; node < graph.Count; node++)
        {
            if (graph.IsExit[node]) continue;
            rowOf[node] = rhs.Count;
            rhs.Add(weights[node]);
        }
        var stay = Stay(chance, HorizonModel.Discount);
        List<LpColumn> columns = [];
        foreach (var operation in graph.Operations)
        {
            var reward = genetonScale * chance * graph.Genetons(operation) + (childReward is null ? 0 : HorizonModel.Discount * chance * childReward[operation.Child]);
            foreach (var target in graph.IsExit[operation.Child] ? graph.Bases : [operation.Child])
            {
                var coefficients = new Coefficients();
                coefficients.Add(rowOf[operation.Female], stay);
                coefficients.Add(rowOf[operation.Male], stay);
                coefficients.Add(rowOf[target], -HorizonModel.Discount * chance);
                columns.Add(coefficients.ToColumn(reward));
            }
        }
        List<int> slacks = [];
        for (var row = 0; row < rhs.Count; row++)
        {
            slacks.Add(columns.Count);
            var slack = new LpColumn(0);
            slack.Add(row, 1);
            columns.Add(slack);
        }
        var solution = Simplex.Solve(columns, rhs, slacks, cancellation);
        if (solution.Status != LpStatus.Optimal) return null;
        var values = new double[graph.Count];
        for (var node = 0; node < graph.Count; node++)
        {
            if (rowOf[node] >= 0) values[node] = Math.Max(0, solution.Duals[rowOf[node]]);
        }
        GiveExitsTheBestBase(graph, values);
        return values;
    }

    public static double[] OfGenetons(BreedingGraph graph, double chance)
    {
        var stay = Stay(chance, IterationDiscount);
        var values = Iterate(graph, GenetonSweeps, Settled, (values, bestBase, node, child) =>
            (chance * graph.Genetons(node) + IterationDiscount * (chance / 2) * (graph.IsExit[child] ? bestBase : values[child])) / stay);
        GiveExitsTheBestBase(graph, values);
        return values;
    }

    public static double[] OfProgress(BreedingGraph graph, double chance, double[] childReward)
    {
        var stay = Stay(chance, HorizonModel.Discount);
        return Iterate(graph, ProgressSweeps, ProgressSettled, (values, _, _, child) => HorizonModel.Discount * (chance / 2) * (childReward[child] + (graph.IsExit[child] ? 0 : values[child])) / stay);
    }

    private static double Stay(double chance, double discount) => 1 - discount * (1 - chance / 2);

    private static double[] Iterate(BreedingGraph graph, int sweeps, double settled, Func<double[], double, int, int, double> valueOf)
    {
        var values = new double[graph.Count];
        for (var sweep = 0; sweep < sweeps; sweep++)
        {
            var before = (double[])values.Clone();
            var bestBase = BestBase(graph, values);
            for (var node = 0; node < graph.Count; node++)
            {
                if (!graph.IsExit[node]) values[node] = graph.UsesOf[node].Select(recipe => valueOf(values, bestBase, node, recipe.Child)).Append(0).Max();
            }
            if (before.Zip(values, (old, latest) => Math.Abs(latest - old)).Max() < settled) break;
        }
        return values;
    }

    private static double BestBase(BreedingGraph graph, double[] values) => graph.Bases.Max(node => values[node]);

    private static void GiveExitsTheBestBase(BreedingGraph graph, double[] values)
    {
        var best = BestBase(graph, values);
        for (var node = 0; node < graph.Count; node++)
        {
            if (graph.IsExit[node]) values[node] = best;
        }
    }
}
