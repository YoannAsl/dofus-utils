namespace AtelierDofus.Core.Breeding;

internal readonly record struct HorizonLength(int SexedSteps, int MergedSteps)
{
    public int Steps => SexedSteps + MergedSteps;
}

internal sealed record PlannedOperation(Operation Operation, int Column);

internal sealed record HorizonInput(BreedingGraph Graph, double Chance, double[][] Stock, int CaptureBudget, double[] TerminalValue, Func<Operation, double> Reward, bool[]? Missing);

internal sealed class HorizonModel
{
    public const double Discount = 0.85;

    private const int Female = (int)Sex.Female;
    private const int Male = (int)Sex.Male;
    private const int Any = 2;
    private static readonly double[] BirthBreakpoints = [0, 0.5, 1, 1.6, 2.6];

    private readonly HorizonInput input;
    private readonly BreedingGraph graph;
    private readonly int[] rowOf;
    private readonly int[] budgetRows;
    private readonly List<double> rhs = [];
    private readonly List<(int Step, int Node)> stockRows = [];
    private readonly List<int> slackOf = [];
    private readonly List<LpColumn> columns = [];
    private readonly List<PlannedOperation>[] plannedAt;

    public HorizonModel(HorizonInput input, HorizonLength length)
    {
        this.input = input;
        Length = length;
        graph = input.Graph;
        rowOf = new int[length.Steps * 3 * graph.Count];
        Array.Fill(rowOf, -1);
        budgetRows = new int[length.Steps];
        plannedAt = new List<PlannedOperation>[length.Steps];

        var (available, operationsAt) = Reachable();
        AddRows(available);
        AddOperations(operationsAt);
        AddLeftovers();
        AddCaptures();
        if (input.Missing is { } missing) AddWantedBirths(missing);
    }

    public long Cells => (long)rhs.Count * columns.Count;
    public HorizonLength Length { get; }
    public int Steps => Length.Steps;

    public IReadOnlyList<PlannedOperation> PlannedAt(int step) => plannedAt[step];

    public HorizonSolution Solve(CancellationToken cancellation) => new(this, Simplex.Solve(columns, rhs, slackOf, cancellation));

    public IEnumerable<int> RowsOf(int node, Sex sex, int from) => Enumerable.Range(from, Steps - from).Select(step => RowOf(node, (int)sex, step)).Where(row => row >= 0);

    public int LeftoverColumn(int row) => slackOf[row];

    private bool IsSexed(int step) => step < Length.SexedSteps;

    private int Key(int node, int sex, int step) => (step * 3 + sex) * graph.Count + node;

    private int RowOf(int node, int sex, int step) => rowOf[Key(node, IsSexed(step) ? sex : Any, step)];

    private static double DiscountAt(int step) => Math.Pow(Discount, step);

    private (bool[][][] Available, List<Operation>[] OperationsAt) Reachable()
    {
        var available = new bool[Steps][][];
        var operationsAt = new List<Operation>[Steps];
        var recipeOperations = graph.Recipes.Select(recipe => new Operation(recipe.First, recipe.Second, recipe.Child)).ToArray();
        for (var step = 0; step < Steps; step++)
        {
            bool[][] here = step == 0
                ? [[.. input.Stock[Female].Select(count => count > 0)], [.. input.Stock[Male].Select(count => count > 0)]]
                : [(bool[])available[step - 1][Female].Clone(), (bool[])available[step - 1][Male].Clone()];
            if (step > 0)
            {
                foreach (var node in operationsAt[step - 1].SelectMany(operation => new[] { operation.Child, operation.Female, operation.Male }).Where(node => !graph.IsExit[node])) here[Female][node] = here[Male][node] = true;
            }
            foreach (var node in graph.Bases) here[Female][node] = here[Male][node] = true;
            if (!IsSexed(step))
            {
                for (var node = 0; node < graph.Count; node++) here[Female][node] = here[Male][node] = here[Female][node] || here[Male][node];
            }
            available[step] = here;
            operationsAt[step] = [.. (IsSexed(step) ? graph.Operations : recipeOperations).Where(operation => here[Female][operation.Female] && here[Male][operation.Male])];
        }
        return (available, operationsAt);
    }

    private void AddRows(bool[][][] available)
    {
        for (var step = 0; step < Steps; step++)
        {
            if (!IsSexed(step)) AddStockRows(available[step][Female], Any, step, node => input.Stock[Female][node] + input.Stock[Male][node]);
            else
            {
                AddStockRows(available[step][Female], Female, step, node => input.Stock[Female][node]);
                AddStockRows(available[step][Male], Male, step, node => input.Stock[Male][node]);
            }
        }
        for (var step = 0; step < Steps; step++)
        {
            budgetRows[step] = rhs.Count;
            rhs.Add(input.CaptureBudget);
        }
    }

    private void AddStockRows(bool[] available, int sex, int step, Func<int, double> stockOf)
    {
        for (var node = 0; node < graph.Count; node++)
        {
            if (!available[node]) continue;
            rowOf[Key(node, sex, step)] = rhs.Count;
            rhs.Add(stockOf(node));
            stockRows.Add((step, node));
        }
    }

    private int AddColumn(LpColumn column)
    {
        columns.Add(column);
        return columns.Count - 1;
    }

    private int AddSlack(int row, double cost = 0)
    {
        var column = new LpColumn(cost);
        column.Add(row, 1);
        return AddColumn(column);
    }

    private void AddOperations(List<Operation>[] operationsAt)
    {
        var chance = input.Chance;
        var kept = 1 - chance / 2;
        for (var step = 0; step < Steps; step++)
        {
            plannedAt[step] = [];
            foreach (var operation in operationsAt[step])
            {
                var isExit = graph.IsExit[operation.Child];
                List<(int Node, double Amount)> outputs = [(operation.Female, kept), (operation.Male, kept)];
                if (!isExit) outputs.Insert(0, (operation.Child, chance));
                var coefficients = new Coefficients();
                AddFrom(coefficients, operation.Female, Female, step, 1);
                AddFrom(coefficients, operation.Male, Male, step, 1);
                foreach (var (node, amount) in outputs)
                {
                    AddFrom(coefficients, node, Female, step + 1, -amount / 2);
                    AddFrom(coefficients, node, Male, step + 1, -amount / 2);
                }
                if (isExit) coefficients.Add(budgetRows[step], -chance);
                var cost = DiscountAt(step) * input.Reward(operation);
                if (step == Steps - 1)
                {
                    foreach (var (node, amount) in outputs) cost += DiscountAt(Steps) * amount * input.TerminalValue[node];
                }
                plannedAt[step].Add(new(operation, AddColumn(coefficients.ToColumn(cost))));
            }
        }
    }

    private void AddFrom(Coefficients coefficients, int node, int sex, int from, double value)
    {
        for (var step = from; step < Steps; step++) coefficients.Add(RowOf(node, sex, step), value);
    }

    private void AddLeftovers()
    {
        foreach (var (row, (step, node)) in stockRows.Index()) slackOf.Add(AddSlack(row, step == Steps - 1 ? DiscountAt(Steps) * input.TerminalValue[node] : 0));
    }

    private void AddCaptures()
    {
        for (var step = 0; step < Steps; step++)
        {
            foreach (var node in graph.Bases)
            {
                foreach (var sex in IsSexed(step) ? [Female, Male] : new[] { Female })
                {
                    var coefficients = new Coefficients();
                    AddFrom(coefficients, node, sex, step + 1, -1);
                    coefficients.Add(budgetRows[step], 1);
                    AddColumn(coefficients.ToColumn(step == Steps - 1 ? DiscountAt(Steps) * input.TerminalValue[node] : 0));
                }
            }
        }
        foreach (var row in budgetRows) slackOf.Add(AddSlack(row));
    }

    private void AddWantedBirths(bool[] missing)
    {
        var expected = BirthBreakpoints.Select(mean => 1 - Math.Exp(-mean)).ToArray();
        var firstStep = new OrderedDictionary<int, int>();
        for (var step = 0; step < Steps; step++)
        {
            foreach (var (operation, _) in plannedAt[step])
            {
                if (missing[operation.Child]) firstStep.TryAdd(operation.Child, step);
            }
        }
        foreach (var (child, start) in firstStep)
        {
            for (var step = start; step < Steps; step++)
            {
                var row = rhs.Count;
                rhs.Add(0);
                foreach (var planned in plannedAt[start..(step + 1)].SelectMany(planned => planned).Where(planned => planned.Operation.Child == child)) columns[planned.Column].Add(row, -input.Chance);
                slackOf.Add(AddSlack(row));
                var weight = step == Steps - 1 ? DiscountAt(step) / (1 - Discount) : DiscountAt(step);
                for (var piece = 1; piece < BirthBreakpoints.Length; piece++)
                {
                    var width = BirthBreakpoints[piece] - BirthBreakpoints[piece - 1];
                    var column = new LpColumn(weight * ((expected[piece] - expected[piece - 1]) / width), width);
                    column.Add(row, 1);
                    AddColumn(column);
                }
            }
        }
    }
}

internal sealed record HorizonSolution(HorizonModel Model, Simplex Solution)
{
    public double Amount(PlannedOperation planned) => Solution.X[planned.Column];

    public double Gain(PlannedOperation planned) =>
        Solution.ReducedCost(planned.Column) - LeftoverCost(planned.Operation.Female, Sex.Female) - LeftoverCost(planned.Operation.Male, Sex.Male);

    public double ValueOfOneMore(int node, Sex sex, int from) => Model.RowsOf(node, sex, from).Sum(row => Solution.Duals[row]);

    public LpColumn PurchaseOf(int node, Sex sex, double price, double most)
    {
        var column = new LpColumn(-price, most);
        foreach (var row in Model.RowsOf(node, sex, from: 0)) column.Add(row, -1);
        return column;
    }

    public HorizonSolution With(IReadOnlyList<LpColumn> purchases, CancellationToken cancellation) => this with { Solution = Solution.Extend(purchases, cancellation) };

    private double LeftoverCost(int node, Sex sex) => Solution.ReducedCost(Model.LeftoverColumn(Model.RowsOf(node, sex, from: 0).First()));
}

internal sealed class Coefficients
{
    private readonly OrderedDictionary<int, double> values = [];

    public void Add(int row, double value)
    {
        if (row >= 0 && value != 0) values[row] = values.GetValueOrDefault(row) + value;
    }

    public LpColumn ToColumn(double cost)
    {
        var column = new LpColumn(cost);
        foreach (var (row, value) in values)
        {
            if (value != 0) column.Add(row, value);
        }
        return column;
    }
}
