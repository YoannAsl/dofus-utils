using AtelierDofus.Core.Breeding;

namespace AtelierDofus.App.ViewModels;

public sealed record PairingSlot(int Pairing, Sex Sex);

public sealed record MountNameViewModel(string Name, string? Colour, string? Origin, string ToolTip, PairingSlot? Slot = null)
{
    public string AccessibleName => $"Copier {Name}";
    public string SexSymbol => (Name.StartsWith('F') ? Sex.Female : Sex.Male).Symbol();

    public static MountNameViewModel Of(string name, MountFamily family, PairingSlot? slot = null)
    {
        if (MountNames.Parse(name, family) is not { } mount) return new(name, null, null, "Copier le nom", slot);
        return new(name, mount.Colour.Label, mount.IsWild ? mount.Origin : $"de {mount.ParentsLabel}", $"{mount.Description} — cliquer pour copier", slot);
    }
}

public sealed record BirthOutcomeViewModel(string Colour, string Labels, string Chance, bool IsTarget, MountNameViewModel Male, MountNameViewModel Female, int Generation)
{
    public string Details => $"G{Generation} · {Labels}";

    public static BirthOutcomeViewModel Of(BirthOutcome outcome, MountFamily family, bool isTarget) => new(
        outcome.Colour.Label,
        string.Join(", ", outcome.Labels),
        BreedingText.Chance(outcome.Probability),
        isTarget,
        MountNameViewModel.Of(outcome.NameOf(Sex.Male), family),
        MountNameViewModel.Of(outcome.NameOf(Sex.Female), family),
        outcome.Colour.Generation);
}
