using System.Text.Json.Serialization;

namespace AtelierDofus.Core.Breeding;

public sealed record RejectedName(int Index, string Code);

public sealed record Pairing(
    IReadOnlyList<string> Pair,
    Sex? Potion,
    bool Final,
    string? Target,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Intended = null)
{
    [JsonIgnore]
    public string Male => Pair[0];

    [JsonIgnore]
    public string Female => Pair[1];

    public string NameOf(Sex sex) => sex == Sex.Male ? Male : Female;
}

public sealed record G1ToAdd(string NodeId, int Females, int Males, string Why);

public sealed record ImpureMount(string Code, string ColourId, IReadOnlyList<string> ParentIds);

public sealed record StablePlan(
    string Family,
    int Read,
    IReadOnlyList<RejectedName> Rejected,
    IReadOnlyList<Pairing> Pairings,
    int Unmatched,
    IReadOnlyList<G1ToAdd> Rebalance,
    string? RebalanceNote,
    IReadOnlyList<ImpureMount> Impures);
