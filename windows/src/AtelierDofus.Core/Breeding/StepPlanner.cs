namespace AtelierDofus.Core.Breeding;

public enum BreedingObjective
{
    Genetons,
    Success,
}

internal sealed record StepInput(BreedingGraph Graph, double Chance, double[][] Stock, int MountCount, bool[]? Missing, bool AvoidsObtained)
{
    public const int CaptureBudget = 30;

    public double Count(int node) => Stock[0][node] + Stock[1][node];
}

internal sealed record PlannedReproduction(MountColour Female, MountColour Male, MountColour Child, int Attempts);

internal sealed record StepDecision(HorizonSolution Solution, IReadOnlyList<PlannedReproduction> Reproductions);

internal static class StepPlanner
{
    private const double GenetonWeightInSuccess = 1e-4;
    private const double RoundingBonus = 0.001;
    private const double RoundingTolerance = 1e-7;
    private const int CellsWanted = 1_500_000;
    private const int MostCells = 3_000_000;

    private static readonly HorizonLength FullHorizon = new(2, 4);
    private static readonly HorizonLength ShortestHorizon = new(1, 0);

    public static StepDecision? Decide(StepInput input, CancellationToken cancellation)
    {
        foreach (var horizon in new[] { FullHorizon, ShortestHorizon })
        {
            if (Solve(input, horizon, cancellation) is { } solution) return new(solution, Round(input, solution, cancellation));
        }
        return null;
    }

    private static HorizonSolution? Solve(StepInput input, HorizonLength horizon, CancellationToken cancellation)
    {
        var problem = ProblemOf(input, cancellation);
        var fitting = FittingModel(problem, horizon);
        HorizonSolution? solution = null;
        foreach (var merged in new[] { fitting.Length.MergedSteps, Math.Max(0, fitting.Length.MergedSteps - 2), 0 })
        {
            var model = merged == fitting.Length.MergedSteps ? fitting : new(problem, fitting.Length with { MergedSteps = merged });
            solution = model.Solve(cancellation);
            if (solution.Solution.IsCertified()) return solution;
        }
        return solution is { Solution.Status: LpStatus.Optimal } ? solution : null;
    }

    private static HorizonInput ProblemOf(StepInput input, CancellationToken cancellation)
    {
        var (graph, chance) = (input.Graph, input.Chance);
        double[] weights = [.. Enumerable.Range(0, graph.Count).Select(node => input.Count(node) + 1)];
        if (input.Missing is not { } missing)
        {
            var genetons = TerminalValues.FromLinearProgram(graph, chance, weights, 1, null, cancellation) ?? TerminalValues.OfGenetons(graph, chance);
            return new(graph, chance, input.Stock, StepInput.CaptureBudget, genetons, operation => chance * graph.Genetons(operation), null);
        }

        const double forever = 1 / (1 - HorizonModel.Discount);
        double[] childReward = [.. missing.Select(isMissing => isMissing ? forever : 0)];
        var terminal = TerminalValues.FromLinearProgram(graph, chance, weights, GenetonWeightInSuccess, childReward, cancellation)
            ?? [.. TerminalValues.OfGenetons(graph, chance).Zip(TerminalValues.OfProgress(graph, chance, childReward), (genetons, progress) => GenetonWeightInSuccess * genetons + progress)];
        return new(graph, chance, input.Stock, StepInput.CaptureBudget, terminal, operation => GenetonWeightInSuccess * chance * graph.Genetons(operation), missing);
    }

    private static HorizonModel FittingModel(HorizonInput problem, HorizonLength horizon)
    {
        while (true)
        {
            var model = new HorizonModel(problem, horizon);
            if (model.Cells <= CellsWanted) return model;
            if (horizon.MergedSteps > 1) horizon = horizon with { MergedSteps = horizon.MergedSteps - 1 };
            else if (model.Cells <= MostCells) return model;
            else if (horizon.MergedSteps > 0) horizon = horizon with { MergedSteps = 0 };
            else if (horizon.SexedSteps > 1) horizon = horizon with { SexedSteps = horizon.SexedSteps - 1 };
            else return model;
        }
    }

    private static IReadOnlyList<PlannedReproduction> Round(StepInput input, HorizonSolution solution, CancellationToken cancellation)
    {
        var useful = input is { Missing: { } missing, AvoidsObtained: true } ? input.Graph.AncestorsOf(missing) : null;
        List<ScoredOperation> scored = [.. solution.Model.PlannedAt(0).Select(planned => ScoreOf(planned, solution, useful))];
        var attempts = WholeAttempts(scored, input.Stock, cancellation);
        var colours = input.Graph.Colours;
        return [.. scored.Zip(attempts).Where(entry => entry.Second > 0).Select(entry => new PlannedReproduction(colours[entry.First.Operation.Female], colours[entry.First.Operation.Male], colours[entry.First.Operation.Child], entry.Second))];
    }

    private static ScoredOperation ScoreOf(PlannedOperation planned, HorizonSolution solution, bool[]? useful)
    {
        if (useful is not null && !useful[planned.Operation.Child]) return new(planned.Operation, 0, -1);
        var amount = solution.Amount(planned);
        var fraction = amount - Math.Floor(amount + 1e-6);
        return new(planned.Operation, amount, solution.Gain(planned) + (fraction > 1e-6 ? RoundingBonus * fraction : 0));
    }

    private static int[] WholeAttempts(List<ScoredOperation> operations, double[][] stock, CancellationToken cancellation)
    {
        var nodeCount = stock[0].Length;
        var (femalesLeft, malesLeft) = ((double[])stock[(int)Sex.Female].Clone(), (double[])stock[(int)Sex.Male].Clone());
        var attempts = new int[operations.Count];
        foreach (var (index, (operation, amount, _)) in operations.Index())
        {
            attempts[index] = (int)Math.Max(0, Math.Min(Math.Floor(amount + 1e-6), Math.Min(femalesLeft[operation.Female], malesLeft[operation.Male])));
            femalesLeft[operation.Female] -= attempts[index];
            malesLeft[operation.Male] -= attempts[index];
        }

        const int source = 0;
        var sink = 2 * nodeCount + 1;
        var flow = new FlowGraph(2 * nodeCount + 2);
        for (var node = 0; node < nodeCount; node++)
        {
            if (femalesLeft[node] > 0) flow.AddEdge(source, 1 + node, femalesLeft[node], 0);
            if (malesLeft[node] > 0) flow.AddEdge(1 + nodeCount + node, sink, malesLeft[node], 0);
        }
        List<(int Edge, int Operation)> edges = [];
        foreach (var (index, (operation, _, score)) in operations.Index())
        {
            if (score < -RoundingTolerance || femalesLeft[operation.Female] < 1 || malesLeft[operation.Male] < 1) continue;
            edges.Add((flow.AddEdge(1 + operation.Female, 1 + nodeCount + operation.Male, 1e9, -score), index));
        }
        flow.Augment(source, sink, cost => cost <= RoundingTolerance, 100_000, 1e-9, NegativeCycle.Stops, cancellation);
        foreach (var (edge, index) in edges) attempts[index] += (int)flow.FlowOn(edge);
        return attempts;
    }

    private sealed record ScoredOperation(Operation Operation, double Amount, double Score);
}
