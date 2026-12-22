using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Trading;

public sealed record ShatterLine(Rune? Rune, long? From, long? To, long Jet, bool IsMalus, bool IsExo)
{
    public string Label => $"{(IsMalus ? "-" : "")}{Rune?.Effect?.Label}";

    public static IReadOnlyList<ShatterLine> Of(ItemWithEffects item) => [.. item.Effects.SelectMany(OfEffect)];

    public static ShatterLine Exo(Rune? rune = null, long jet = 1) => new(rune, null, null, jet, IsMalus: false, IsExo: true);

    public bool GivesRune => Rune is not null && !IsMalus;

    public ShatterInput InputAt(Func<long, long?> readPrice) => new(Math.Max(0, Jet), Rune!.Effect!.Weight, Rune.Value, IsMalus, IsExo, IsMalus ? null : readPrice(Rune.Id));

    public ShatterLine WithJet(ShatterJet jet) => IsExo || From is not { } from || To is not { } to ? this : this with
    {
        Jet = jet switch { ShatterJet.Min => from, ShatterJet.Max => to, _ => Middle(from, to) },
    };

    public long Clamp(double jet) => (long)Math.Min(To ?? double.PositiveInfinity, Math.Max(From ?? 1, Rounding.Whole(jet)));

    public static ReadJets Apply(IReadOnlyList<ShatterLine> built, IReadOnlyList<ReadEffect> effects)
    {
        var lines = built.ToList();
        var unread = lines.Index().Where(line => line.Item.From != line.Item.To).Select(line => line.Index).ToHashSet();
        var read = new HashSet<int>();
        var exos = new List<ShatterLine>();
        foreach (var effect in effects)
        {
            var isMalus = effect.Value < 0;
            var index = lines.Index().Where(line => !read.Contains(line.Index) && line.Item.Rune?.Characteristic == effect.Characteristic && line.Item.IsMalus == isMalus).Select(line => line.Index).FirstOrDefault(-1);
            if (index >= 0)
            {
                lines[index] = lines[index] with { Jet = Math.Abs(effect.Value) };
                read.Add(index);
                unread.Remove(index);
                continue;
            }
            if (isMalus || GameData.BaseRune(effect.Characteristic) is not { } rune || lines.Any(line => line.Rune?.Characteristic == effect.Characteristic)) continue;
            exos.Add(Exo(rune, effect.Value));
        }
        return new([.. lines, .. exos], unread);
    }

    private static IEnumerable<ShatterLine> OfEffect(ItemEffect effect)
    {
        if (GameData.BaseRune(effect.Characteristic) is not { } rune) yield break;
        var from = Math.Abs((long)effect.From);
        var to = Math.Max(from, Math.Abs((long)effect.To));
        yield return new(rune, from, to, Middle(from, to), !GameData.GivesRunes(effect.EffectId), IsExo: false);
    }

    private static long Middle(long from, long to) => (from + to + 1) / 2;
}

public enum ShatterJet
{
    Min,
    Middle,
    Max,
}

public sealed record ReadJets(IReadOnlyList<ShatterLine> Lines, IReadOnlySet<int> Unread);
