using System.Text.Json;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Items;

public sealed record Rune(int Id, string Name, int Level, string Img, int? EffectId, double Value, int? Characteristic)
{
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

    private static readonly HashSet<int> RuneIds = [.. Runes.Select(rune => rune.Id)];
    private static readonly HashSet<int> SmithmagicRuneIds = [.. RuneIds, .. TranscendenceRunes.Select(rune => rune.Id)];
    private static readonly HashSet<int> FuelIds = [.. BreedingFuels.Select(fuel => fuel.Id)];
    private static readonly Dictionary<string, Rune> RuneByComparableName = Runes.DistinctBy(rune => ComparableRuneName(rune.Name)).ToDictionary(rune => ComparableRuneName(rune.Name));

    public static bool IsRune(long id) => id <= int.MaxValue && RuneIds.Contains((int)id);

    public static bool IsSmithmagicRune(long id) => id <= int.MaxValue && SmithmagicRuneIds.Contains((int)id);

    public static bool IsBreedingFuel(long id) => id <= int.MaxValue && FuelIds.Contains((int)id);

    public static Rune? FindRuneByOcrName(string? name)
    {
        var comparable = ComparableRuneName(name);
        return comparable.Length == 0 ? null : RuneByComparableName.GetValueOrDefault(comparable);
    }

    private static string ComparableRuneName(string? name)
    {
        var words = NotAlphanumeric().Split(GameText.Normalize(name)).Where(word => word is not ("" or "rune" or "runes"));
        return string.Join(' ', words);
    }

    private static T[] Load<T>(string resource)
    {
        using var stream = typeof(GameData).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"Missing embedded data {resource}.");
        return JsonSerializer.Deserialize<T[]>(stream, JsonSerializerOptions.Web) ?? throw new InvalidOperationException($"Empty embedded data {resource}.");
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotAlphanumeric();
}
