namespace AtelierDofus.Core.Smithmagic;

public sealed record ForgeRow(int? Min, int? Max, int? Value, bool IsPercent, string Label, string Text)
{
    public IReadOnlyList<int?> Stock { get; init; } = [];

    public bool Equals(ForgeRow? other) =>
        other is not null && Min == other.Min && Max == other.Max && Value == other.Value && IsPercent == other.IsPercent && Label == other.Label && Text == other.Text && Stock.SequenceEqual(other.Stock);

    public override int GetHashCode() => HashCode.Combine(Min, Max, Value, Label);
}

public sealed record ForgeReading(string Item, double? Reliquat, IReadOnlyList<ForgeRow> Rows, bool IsSettled = false)
{
    public bool Equals(ForgeReading? other) =>
        other is not null && Item == other.Item && Reliquat == other.Reliquat && IsSettled == other.IsSettled && Rows.SequenceEqual(other.Rows);

    public override int GetHashCode() => HashCode.Combine(Item, Reliquat, Rows.Count);
}
