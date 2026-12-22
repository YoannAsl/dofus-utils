using System.Text.Json.Serialization;

namespace AtelierDofus.Core.Breeding;

[JsonConverter(typeof(JsonStringEnumConverter<Sex>))]
public enum Sex
{
    [JsonStringEnumMemberName("F")]
    Female,

    [JsonStringEnumMemberName("M")]
    Male,
}

public static class Sexes
{
    public static IReadOnlyList<Sex> Both { get; } = [Sex.Female, Sex.Male];

    public static char Letter(this Sex sex) => sex == Sex.Female ? 'F' : 'M';

    public static string Symbol(this Sex sex) => sex == Sex.Female ? "♀" : "♂";

    public static Sex Other(this Sex sex) => sex == Sex.Female ? Sex.Male : Sex.Female;
}

public sealed record Mount(MountFamily Family, string Code, Sex Sex, MountColour Colour, string Type, IReadOnlyList<MountColour> Parents)
{
    public bool IsWild => Parents.Count == 0;

    public string Origin => IsWild
        ? Sex == Sex.Female ? "capturée" : "capturé"
        : $"{(Sex == Sex.Female ? "née" : "né")} de {ParentsLabel}";

    public string ParentsLabel => string.Join(" × ", Parents.Select(parent => parent.Label));

    public string Description => $"{(Sex == Sex.Female ? "Femelle" : "Mâle")} · {Colour.Label} · {Origin}";
}
