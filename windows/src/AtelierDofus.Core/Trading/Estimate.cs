namespace AtelierDofus.Core.Trading;

public enum Bound
{
    Exact,
    AtLeast,
    AtMost,
}

public readonly record struct Estimate(double Value, Bound Bound = Bound.Exact)
{
    public bool IsSurelyPositive => Bound != Bound.AtMost && Value > 0;
    public bool IsSurelyNegative => Bound != Bound.AtLeast && Value < 0;

    public Estimate? Minus(Estimate other)
    {
        var otherBound = other.Bound switch { Bound.AtLeast => Bound.AtMost, Bound.AtMost => Bound.AtLeast, _ => Bound.Exact };
        if (Bound != Bound.Exact && otherBound != Bound.Exact && Bound != otherBound) return null;
        return new(Value - other.Value, Bound == Bound.Exact ? otherBound : Bound);
    }
}
