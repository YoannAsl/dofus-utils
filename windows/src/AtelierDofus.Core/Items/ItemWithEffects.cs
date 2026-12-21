namespace AtelierDofus.Core.Items;

public readonly record struct EffectRange(int Characteristic, int Min, int Max);

public sealed record ItemEffect(int EffectId, int From, int To, int Characteristic);

public sealed record ItemWithEffects(GameItem Item, IReadOnlyList<ItemEffect> Effects)
{
    public bool Has(EffectRange range) => Effects.Any(effect =>
        effect.Characteristic == range.Characteristic
        && Math.Abs(effect.From) == Math.Abs(range.Min)
        && Math.Abs(effect.To == 0 ? effect.From : effect.To) == Math.Abs(range.Max));
}
