using System.Text.Json;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Items;

public sealed record RuneEffect(int Id, string Label, string Unit, double Weight, string Family);

public sealed record Rune(int Id, string Name, int Level, string Img, int? EffectId, double Value, int? Characteristic)
{
    private const string Prefix = "Rune ";

    public string ShortName => Name.StartsWith(Prefix, StringComparison.Ordinal) ? Name[Prefix.Length..].TrimStart() : Name;
    public int Tier => ShortName.StartsWith("Pa ", StringComparison.Ordinal) ? 2 : ShortName.StartsWith("Ra ", StringComparison.Ordinal) ? 3 : 1;
    public string BaseName => Tier == 1 ? ShortName : ShortName[3..];
    public RuneEffect? Effect => EffectId is { } id ? GameData.Effect(id) : null;
    public double Density => Rounding.Cents(Value * (Effect?.Weight ?? 0));

    public GameItem ToItem() => new(Id, Name, Level, TypeName: "Rune de forgemagie", IconUrl: Img);
}

public sealed record BreedingFuel(int Id, string Name, int IconId, int Recharge, int? Cap, string Gauge)
{
    public GameItem ToItem() => new(Id, Name, TypeName: "Carburant d’élevage", IconUrl: DofusDbClient.IconUrl(IconId));
}

public static partial class GameData
{
    public static IReadOnlyList<Rune> Runes { get; } = Load<Rune>("runes.json");
    public static IReadOnlyList<Rune> TranscendenceRunes { get; } = Load<Rune>("transcendence-runes.json");
    public static IReadOnlyList<BreedingFuel> BreedingFuels { get; } = Load<BreedingFuel>("breeding-fuels.json");

    private static readonly Dictionary<int, RuneEffect> Effects = Load<RuneEffect>("effects.json").ToDictionary(effect => effect.Id);
    private static readonly HashSet<int> RuneIds = [.. Runes.Select(rune => rune.Id)];
    private static readonly Dictionary<long, Rune> SmithmagicRuneById = Runes.Concat(TranscendenceRunes).ToDictionary(rune => (long)rune.Id);
    private static readonly HashSet<int> FuelIds = [.. BreedingFuels.Select(fuel => fuel.Id)];
    private static readonly Dictionary<string, Rune> RuneByComparableName = Runes.DistinctBy(rune => ComparableRuneName(rune.Name)).ToDictionary(rune => ComparableRuneName(rune.Name));

    private static readonly HashSet<int> RuneEffectIds = [.. Runes.Where(rune => rune.EffectId is not null).Select(rune => rune.EffectId!.Value)];
    private static readonly Dictionary<int, Rune> BaseRuneByCharacteristic = Runes
        .Where(rune => rune is { Characteristic: not null, Effect.Weight: > 0 })
        .GroupBy(rune => rune.Characteristic!.Value)
        .ToDictionary(runes => runes.Key, runes => runes.MinBy(rune => rune.Value)!);

    public static IReadOnlyList<Rune> BaseRunes { get; } = [.. BaseRuneByCharacteristic.Values.OrderBy(rune => rune.Effect!.Label, French.Alphabetical)];

    public static Rune? BaseRune(int characteristic) => BaseRuneByCharacteristic.GetValueOrDefault(characteristic);

    public static IReadOnlyList<Rune> DenseRunes { get; } = [.. Runes.Where(rune => rune.Density > 0).OrderBy(rune => rune.Name, French.Alphabetical)];

    public static Rune? RuneOfTier(Rune rune, int tier) => Runes.LastOrDefault(other => other.BaseName == rune.BaseName && other.Tier == tier);

    public static bool GivesRunes(int effectId) => RuneEffectIds.Contains(effectId);

    public static bool IsRune(long id) => id <= int.MaxValue && RuneIds.Contains((int)id);

    public static bool IsSmithmagicRune(long id) => SmithmagicRuneById.ContainsKey(id);

    public static Rune? SmithmagicRune(long id) => SmithmagicRuneById.GetValueOrDefault(id);

    public static RuneEffect? Effect(int id) => Effects.GetValueOrDefault(id);

    public static Rune? FindRune(string name) => FindByTypedName(Runes, name);

    public static Rune? FindSmithmagicRune(string name) => FindByTypedName(Runes.Concat(TranscendenceRunes), name);

    public static bool IsBreedingFuel(long id) => id <= int.MaxValue && FuelIds.Contains((int)id);

    public static Rune? FindRuneByOcrName(string? name)
    {
        var comparable = ComparableRuneName(name);
        return comparable.Length == 0 ? null : RuneByComparableName.GetValueOrDefault(comparable);
    }

    private static Rune? FindByTypedName(IEnumerable<Rune> runes, string name)
    {
        var typed = TypedRuneName(name.Trim());
        return runes.FirstOrDefault(rune => TypedRuneName(rune.Name) == typed);
    }

    private static string TypedRuneName(string name) => RunePrefix().Replace(GameText.Normalize(name), "");

    private static string ComparableRuneName(string? name)
    {
        var words = NotAlphanumeric().Split(GameText.Normalize(name)).Where(word => word is not ("" or "rune" or "runes"));
        return string.Join(' ', words);
    }

    internal static T[] Load<T>(string resource)
    {
        using var stream = typeof(GameData).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"Missing embedded data {resource}.");
        return JsonSerializer.Deserialize<T[]>(stream, JsonSerializerOptions.Web) ?? throw new InvalidOperationException($"Empty embedded data {resource}.");
    }

    [GeneratedRegex(@"^rune\s+")]
    private static partial Regex RunePrefix();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotAlphanumeric();
}
