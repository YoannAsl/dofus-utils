namespace AtelierDofus.Core.Breeding;

internal sealed class LpColumn(double cost, double upper = double.PositiveInfinity)
{
    public List<int> Rows { get; } = [];
    public List<double> Values { get; } = [];
    public double Cost { get; } = cost;
    public double Upper { get; } = upper;

    public void Add(int row, double value)
    {
        Rows.Add(row);
        Values.Add(value);
    }
}

internal enum LpStatus
{
    Optimal,
    Unbounded,
    TooManyIterations,
}

internal sealed class Simplex
{
    private const double PivotTolerance = 1e-7;
    private const double RatioRelaxation = 1e-9;
    private const double PriceTolerance = 1e-9;
    private const double Perturbation = 1e-7;
    private const int DegenerateStepsBeforeBland = 50;
    private const int MaxIterations = 100_000;

    private readonly int rowCount;
    private readonly int columnCount;
    private readonly double[] tableau;
    private readonly double[] upper;
    private readonly double[] beta;
    private readonly int[] basis;
    private readonly int[] basisRow;
    private readonly bool[] atUpper;
    private readonly double[] reducedCost;
    private readonly double[] devexWeight;
    private readonly IReadOnlyList<LpColumn> columns;
    private readonly double[] rhs;
    private readonly int[] initialBasis;

    private Simplex(IReadOnlyList<LpColumn> columns, double[] rhs, int[] initialBasis)
    {
        this.columns = columns;
        this.rhs = rhs;
        this.initialBasis = initialBasis;
        (rowCount, columnCount) = (rhs.Length, columns.Count);
        tableau = new double[rowCount * columnCount];
        upper = [.. columns.Select(column => column.Upper)];
        beta = new double[rowCount];
        basis = (int[])initialBasis.Clone();
        basisRow = new int[columnCount];
        Array.Fill(basisRow, -1);
        atUpper = new bool[columnCount];
        reducedCost = [.. columns.Select(column => column.Cost)];
        devexWeight = new double[columnCount];
        Array.Fill(devexWeight, 1);
        X = new double[columnCount];
        Duals = new double[rowCount];
    }

    public LpStatus Status { get; private set; }
    public double[] X { get; }
    public double[] Duals { get; }
    public double Objective { get; private set; }

    public double ReducedCost(int column) => reducedCost[column];

    public static Simplex Solve(IReadOnlyList<LpColumn> columns, IReadOnlyList<double> rhs, IReadOnlyList<int> initialBasis, CancellationToken cancellation)
    {
        var solver = new Simplex(columns, [.. rhs], [.. initialBasis]);
        solver.Start();
        solver.Finish(cancellation);
        return solver;
    }

    public Simplex Extend(IReadOnlyList<LpColumn> extra, CancellationToken cancellation)
    {
        var solver = new Simplex([.. columns, .. extra], rhs, initialBasis);
        solver.StartFrom(this, extra);
        solver.Finish(cancellation);
        return solver;
    }

    public bool IsCertified()
    {
        if (Status != LpStatus.Optimal) return false;
        var scale = 1 + Math.Abs(Objective);
        return PrimalResidual() < 1e-6 && BoundViolation() < 1e-6 && Math.Abs(DualObjective() - Objective) < 1e-6 * scale && LargestReducedCost() < 1e-5 * scale;
    }

    private void Start()
    {
        for (var column = 0; column < columnCount; column++)
        {
            var (rows, values) = (columns[column].Rows, columns[column].Values);
            for (var entry = 0; entry < rows.Count; entry++) tableau[rows[entry] * columnCount + column] += values[entry];
        }
        for (var row = 0; row < rowCount; row++)
        {
            beta[row] = rhs[row] + Perturbation * (1 + row * 7919 % 1000 * 0.001);
            basisRow[basis[row]] = row;
        }
        for (var row = 0; row < rowCount; row++)
        {
            var basicCost = columns[basis[row]].Cost;
            if (basicCost == 0) continue;
            var values = Row(row);
            for (var column = 0; column < values.Length; column++)
            {
                if (values[column] != 0) reducedCost[column] -= basicCost * values[column];
            }
        }
        foreach (var column in basis) reducedCost[column] = 0;
    }

    private void StartFrom(Simplex solved, IReadOnlyList<LpColumn> extra)
    {
        for (var row = 0; row < rowCount; row++)
        {
            solved.Row(row).CopyTo(Row(row));
            foreach (var (index, column) in extra.Index())
            {
                var value = 0.0;
                for (var entry = 0; entry < column.Rows.Count; entry++) value += solved.tableau[row * solved.columnCount + initialBasis[column.Rows[entry]]] * column.Values[entry];
                tableau[row * columnCount + solved.columnCount + index] = value;
            }
        }
        solved.reducedCost.CopyTo(reducedCost, 0);
        foreach (var (index, column) in extra.Index()) reducedCost[solved.columnCount + index] = PriceOf(column, solved.Duals);
        solved.beta.CopyTo(beta, 0);
        solved.basis.CopyTo(basis, 0);
        solved.basisRow.CopyTo(basisRow, 0);
        solved.atUpper.CopyTo(atUpper, 0);
        solved.devexWeight.CopyTo(devexWeight, 0);
    }

    private Span<double> Row(int row) => tableau.AsSpan(row * columnCount, columnCount);

    private (int Column, int Direction)? ChooseEntering(bool useBland) => useBland ? FirstImproving() : SteepestImproving();

    private (int, int)? FirstImproving()
    {
        for (var column = 0; column < columnCount; column++)
        {
            if (basisRow[column] >= 0) continue;
            if (!atUpper[column] && reducedCost[column] > PriceTolerance) return (column, 1);
            if (atUpper[column] && reducedCost[column] < -PriceTolerance) return (column, -1);
        }
        return null;
    }

    private (int, int)? SteepestImproving()
    {
        var best = 0.0;
        (int, int)? choice = null;
        for (var column = 0; column < reducedCost.Length; column++)
        {
            var cost = reducedCost[column];
            var direction = cost > PriceTolerance && !atUpper[column] && basisRow[column] < 0 ? 1 : cost < -PriceTolerance && atUpper[column] ? -1 : 0;
            if (direction == 0) continue;
            var score = cost * cost / devexWeight[column];
            if (score > best) (best, choice) = (score, (column, direction));
        }
        return choice;
    }

    private LpStatus Iterate(CancellationToken cancellation)
    {
        var pivotColumns = new int[columnCount];
        var touchedRows = new int[rowCount];
        var touchedValues = new double[rowCount];
        var degenerateSteps = 0;

        for (var step = 0; step < MaxIterations; step++)
        {
            cancellation.ThrowIfCancellationRequested();
            if (ChooseEntering(degenerateSteps > DegenerateStepsBeforeBland) is not var (entering, direction)) return LpStatus.Optimal;

            var touched = 0;
            for (var row = 0; row < rowCount; row++)
            {
                var value = tableau[row * columnCount + entering];
                if (value == 0) continue;
                (touchedRows[touched], touchedValues[touched]) = (row, value);
                touched++;
            }
            var (leavingRow, stepLength, leavesAtUpper) = ChooseLeaving(entering, direction, touchedRows.AsSpan(0, touched), touchedValues);
            if (double.IsPositiveInfinity(stepLength)) return LpStatus.Unbounded;
            if (stepLength < 0) stepLength = 0;

            for (var index = 0; index < touched; index++) beta[touchedRows[index]] -= stepLength * direction * touchedValues[index];
            if (leavingRow < 0)
            {
                atUpper[entering] = direction > 0;
                degenerateSteps = 0;
                continue;
            }

            degenerateSteps = stepLength < 1e-12 ? degenerateSteps + 1 : 0;
            var enteringValue = (atUpper[entering] ? upper[entering] : 0) + direction * stepLength;
            var pivot = tableau[leavingRow * columnCount + entering];
            var pivotEntries = Pivot(entering, leavingRow, pivot, touchedRows.AsSpan(0, touched), touchedValues, pivotColumns);
            Reprice(entering, basis[leavingRow], pivot, Row(leavingRow), pivotEntries);

            basisRow[basis[leavingRow]] = -1;
            atUpper[basis[leavingRow]] = leavesAtUpper;
            basis[leavingRow] = entering;
            basisRow[entering] = leavingRow;
            atUpper[entering] = false;
            beta[leavingRow] = enteringValue;
        }
        return LpStatus.TooManyIterations;
    }

    private (int Row, double Step, bool LeavesAtUpper) ChooseLeaving(int entering, int direction, ReadOnlySpan<int> rows, double[] values)
    {
        var relaxedStep = upper[entering];
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var rate = direction * values[index];
            if (rate > PivotTolerance) relaxedStep = Math.Min(relaxedStep, (beta[row] + RatioRelaxation) / rate);
            else if (rate < -PivotTolerance && upper[basis[row]] is var bound && !double.IsPositiveInfinity(bound)) relaxedStep = Math.Min(relaxedStep, (bound - beta[row] + RatioRelaxation) / -rate);
        }
        if (!(relaxedStep < upper[entering])) return (-1, upper[entering], false);

        var leavingRow = -1;
        var stepLength = relaxedStep;
        var largestPivot = 0.0;
        var leavesAtUpper = false;
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var rate = direction * values[index];
            if (Math.Abs(rate) <= PivotTolerance) continue;
            var isFalling = rate > 0;
            var ratio = isFalling ? beta[row] / rate : (upper[basis[row]] - beta[row]) / -rate;
            if (double.IsPositiveInfinity(ratio) || ratio > relaxedStep || Math.Abs(values[index]) <= largestPivot) continue;
            (largestPivot, leavingRow, stepLength, leavesAtUpper) = (Math.Abs(values[index]), row, ratio, !isFalling);
        }
        return (leavingRow, stepLength, leavesAtUpper);
    }

    private ReadOnlySpan<int> Pivot(int entering, int pivotRow, double pivot, ReadOnlySpan<int> rows, double[] values, int[] pivotColumns)
    {
        var source = Row(pivotRow);
        var count = 0;
        for (var column = 0; column < source.Length; column++)
        {
            if (source[column] == 0) continue;
            source[column] /= pivot;
            pivotColumns[count++] = column;
        }
        source[entering] = 1;
        var entries = pivotColumns.AsSpan(0, count);
        for (var index = 0; index < rows.Length; index++)
        {
            if (rows[index] == pivotRow) continue;
            var target = Row(rows[index]);
            var factor = values[index];
            foreach (var column in entries) target[column] -= factor * source[column];
            target[entering] = 0;
        }
        return entries;
    }

    private void Reprice(int entering, int leaving, double pivot, ReadOnlySpan<double> pivotValues, ReadOnlySpan<int> pivotColumns)
    {
        var enteringCost = reducedCost[entering];
        var enteringWeight = devexWeight[entering];
        foreach (var column in pivotColumns)
        {
            var value = pivotValues[column];
            if (enteringCost != 0) reducedCost[column] -= enteringCost * value;
            if (basisRow[column] >= 0 || column == entering) continue;
            var weight = value * value * enteringWeight;
            if (weight > devexWeight[column]) devexWeight[column] = weight;
        }
        reducedCost[entering] = 0;
        devexWeight[leaving] = Math.Max(enteringWeight / (pivot * pivot), 1);
    }

    private void Finish(CancellationToken cancellation)
    {
        Status = Iterate(cancellation);
        var residual = (double[])rhs.Clone();
        for (var column = 0; column < columnCount; column++)
        {
            if (basisRow[column] >= 0 || !atUpper[column]) continue;
            X[column] = upper[column];
            var (rows, values) = (columns[column].Rows, columns[column].Values);
            for (var entry = 0; entry < rows.Count; entry++) residual[rows[entry]] -= values[entry] * upper[column];
        }
        for (var row = 0; row < rowCount; row++)
        {
            var values = Row(row);
            var value = 0.0;
            for (var entry = 0; entry < rowCount; entry++)
            {
                if (residual[entry] != 0) value += values[initialBasis[entry]] * residual[entry];
            }
            X[basis[row]] = Math.Abs(value) < 1e-9 ? 0 : value;
        }
        for (var row = 0; row < rowCount; row++) Duals[row] = columns[initialBasis[row]].Cost - reducedCost[initialBasis[row]];
        for (var column = 0; column < columnCount; column++) Objective += columns[column].Cost * X[column];
    }

    private double PrimalResidual()
    {
        var reached = new double[rowCount];
        for (var column = 0; column < columnCount; column++)
        {
            var (rows, values) = (columns[column].Rows, columns[column].Values);
            for (var entry = 0; entry < rows.Count; entry++) reached[rows[entry]] += values[entry] * X[column];
        }
        var largest = 0.0;
        for (var row = 0; row < rowCount; row++) largest = Math.Max(largest, Math.Abs(reached[row] - rhs[row]));
        return largest;
    }

    private double BoundViolation()
    {
        var largest = 0.0;
        for (var column = 0; column < columnCount; column++) largest = Math.Max(largest, Math.Max(-X[column], X[column] - upper[column]));
        return largest;
    }

    private double LargestReducedCost()
    {
        var largest = 0.0;
        for (var column = 0; column < columnCount; column++)
        {
            var price = PriceOf(columns[column], Duals);
            var isAtLower = X[column] < 1e-9;
            var isAtUpper = X[column] > upper[column] - 1e-9;
            if (isAtLower && isAtUpper) continue;
            largest = Math.Max(largest, isAtLower ? price : isAtUpper ? -price : Math.Abs(price));
        }
        return largest;
    }

    private double DualObjective()
    {
        var total = 0.0;
        for (var row = 0; row < rowCount; row++) total += Duals[row] * rhs[row];
        for (var column = 0; column < columnCount; column++)
        {
            if (!double.IsPositiveInfinity(upper[column]) && PriceOf(columns[column], Duals) is > 0 and var price) total += upper[column] * price;
        }
        return total;
    }

    private static double PriceOf(LpColumn column, double[] duals)
    {
        var price = column.Cost;
        for (var entry = 0; entry < column.Rows.Count; entry++) price -= duals[column.Rows[entry]] * column.Values[entry];
        return price;
    }
}
