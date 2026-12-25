namespace AtelierDofus.Core.Storage;

public enum TradeKind
{
    Craft,
    Smithmagic,
    Sale,
}

public sealed record ShatterRune(long RuneId, long Quantity, double? Price);

public sealed record Shatter(string Id, string Date, long? ItemId, string ItemName, long? IconId, long? Level, long Quantity, long UnitCost, double? Coefficient, IReadOnlyList<ShatterRune> Runes);

public sealed record TradeRune(long RuneId, long Count, double UnitPrice);

public sealed record Trade(string Id, string Date, TradeKind Kind, long ItemId, string ItemName, long? IconId, long? Level, long Quantity, long Amount, long Fees, IReadOnlyList<TradeRune> Runes);

public sealed record WebBackup(
    IReadOnlyDictionary<long, long> Prices,
    IReadOnlyList<Shatter> Shatters,
    IReadOnlyDictionary<long, double> ShatterCoefficients,
    IReadOnlyList<Trade> Trades,
    DateTimeOffset? ExportedAt = null);

public sealed class InvalidBackupException(IReadOnlyList<string> problems) : Exception(string.Join(Environment.NewLine, problems))
{
    public IReadOnlyList<string> Problems { get; } = problems;
}
