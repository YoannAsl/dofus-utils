using System.Collections.ObjectModel;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class PairingViewModel : ObservableObject
{
    private readonly MountFamily family;
    private readonly Pairing pairing;
    private readonly Action<int, bool> setDone;
    private readonly Lazy<IReadOnlyList<BirthOutcome>> outcomes;
    private bool isDone;

    public PairingViewModel(PlanStep step, MountFamily family, Action<int, bool> setDone)
    {
        this.family = family;
        this.setDone = setDone;
        (pairing, Index) = step;
        Male = MountNameViewModel.Of(pairing.Male, family, new(Index, Sex.Male));
        Female = MountNameViewModel.Of(pairing.Female, family, new(Index, Sex.Female));
        outcomes = new(() => MountNames.Parse(pairing.Male, family) is { } male && MountNames.Parse(pairing.Female, family) is { } female ? Offspring.Outcomes(male, female) : []);
    }

    public int Index { get; }
    public MountNameViewModel Male { get; }
    public MountNameViewModel Female { get; }
    public string DoneLabel => $"Accouplement {Index + 1} fait";
    public string Target => pairing.Target is { } target ? LabelOf(target) : "Petit visé inconnu";
    public string? Chance => TargetOutcome is { } outcome ? BreedingText.Chance(outcome.Probability) : null;
    public MountNameViewModel? MaleBaby => BabyOf(Sex.Male);
    public MountNameViewModel? FemaleBaby => BabyOf(Sex.Female);
    public string? Potion => pairing.Potion switch { Sex.Female => "Potion femelle", Sex.Male => "Potion mâle", _ => null };
    public string? PotionReason => pairing.Potion switch
    {
        Sex.Female => "Dans l’étable, des partenaires attendent une femelle de cette couleur, pas un mâle",
        Sex.Male => "Dans l’étable, des partenaires attendent un mâle de cette couleur, pas une femelle",
        _ => null,
    };
    public string? OffTargetWarning => pairing.Intended is { } intended && pairing.Target is { } target && intended != target
        ? $"Le plan visait {LabelOf(intended)}, mais avec ces deux montures le jeu visera {LabelOf(target)} (à cause de leurs parents)."
        : null;
    public IReadOnlyList<BirthOutcomeViewModel> Outcomes => IsOpen ? [.. outcomes.Value.Select(outcome => BirthOutcomeViewModel.Of(outcome, family, outcome.Colour.Id == pairing.Target))] : [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Outcomes))]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMaleQueued), nameof(IsFemaleQueued), nameof(IsQueued))]
    public partial NameRole? QueuedRole { get; private set; }

    public bool IsMaleQueued => QueuedRole == NameRole.Male;
    public bool IsFemaleQueued => QueuedRole == NameRole.Female;
    public bool IsQueued => QueuedRole is not null;

    public bool IsDone
    {
        get => isDone;
        set
        {
            if (value != isDone) setDone(Index, value);
        }
    }

    private BirthOutcome? TargetOutcome => outcomes.Value.FirstOrDefault(outcome => outcome.Colour.Id == pairing.Target);

    public void Show(bool done)
    {
        if (done == isDone) return;
        isDone = done;
        OnPropertyChanged(nameof(IsDone));
    }

    public void Show(QueuedName? queued) => QueuedRole = queued is { Role: NameRole.Male or NameRole.Female } && queued.Pairing == Index ? queued.Role : null;

    private MountNameViewModel? BabyOf(Sex sex) => TargetOutcome is { } outcome ? MountNameViewModel.Of(outcome.NameOf(sex), family) : null;

    private string LabelOf(string colour) => family.Colour(colour)?.Label ?? colour;
}

public sealed partial class PlanSectionViewModel(string title, string? targets, IReadOnlyList<PairingViewModel> pairings) : ObservableObject
{
    public string Title => title;
    public string? Targets => targets;
    public IReadOnlyList<PairingViewModel> Pairings => pairings;
    public PlanRemark AllDone { get; } = new("Tous faits.");

    [ObservableProperty]
    public partial string Progress { get; private set; } = "";

    public void Refresh() => Progress = $"{pairings.Count(pairing => pairing.IsDone)}/{pairings.Count}";
}

public sealed record PlanRemark(string Text);

public sealed record AddedG1(string Colour, string Females, string Males, string Why);

public sealed record AddedG1s(string? Note, IReadOnlyList<AddedG1> Lines);

public sealed record CapturedG1(string Colour, string Count);

public sealed partial class G1Shopping(string title, IReadOnlyList<CapturedG1> lines) : ObservableObject
{
    public string Title => title;
    public IReadOnlyList<CapturedG1> Lines => lines;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }
}

public sealed record ImpureG1s(string Title, IReadOnlyList<MountNameViewModel> Names);

public sealed partial class PlanViewModel : ObservableObject
{
    private readonly MountFamily family;
    private readonly StableStore store;
    private StablePlan? plan;
    private QueuedName? queued;
    private IReadOnlyList<PlanSectionViewModel> sections = [];
    private IReadOnlyList<object> notes = [];
    private G1Shopping? shopping;

    public PlanViewModel(MountFamily family, StableStore store, StableViewModel stable)
    {
        this.family = family;
        this.store = store;
        Stable = stable;
        store.Changed += Refresh;
        Refresh();
    }

    public StableViewModel Stable { get; }

    public ObservableCollection<object> Rows { get; } = [];

    [ObservableProperty]
    public partial bool HidesDone { get; set; }

    [ObservableProperty]
    public partial bool IsOutdated { get; private set; }

    public bool HasPlan => plan is not null;
    public bool HasPairings => plan is { Pairings.Count: > 0 };
    public int PairingCount => plan?.Pairings.Count ?? 0;
    public int DoneCount => sections.Sum(section => section.Pairings.Count(pairing => pairing.IsDone));

    public string? Summary
    {
        get
        {
            if (plan is null) return null;
            var ignored = plan.Rejected.Count > 0 ? $", {BreedingText.Counted(plan.Rejected.Count, "monture ignorée", "montures ignorées")}" : "";
            return $"{BreedingText.Counted(DoneCount, "fait")} sur {BreedingText.Counted(PairingCount, "accouplement")}{ignored}. Après les naissances, recapture l’étable et recalcule.";
        }
    }

    public void Show(QueuedName? latest)
    {
        queued = latest;
        foreach (var pairing in sections.SelectMany(section => section.Pairings)) pairing.Show(queued);
    }

    partial void OnHidesDoneChanged(bool value) => ShowRows();

    private void Refresh()
    {
        var stable = store.Of(family);
        if (!ReferenceEquals(stable.Plan, plan))
        {
            plan = stable.Plan;
            Rows.Clear();
            Arrange();
        }
        IsOutdated = stable.IsPlanOutdated(family);
        var done = stable.Done.ToHashSet();
        foreach (var section in sections)
        {
            foreach (var pairing in section.Pairings) pairing.Show(done.Contains(pairing.Index));
            section.Refresh();
        }
        Show(queued);
        ShowRows();
        OnPropertyChanged(string.Empty);
    }

    private void Arrange()
    {
        (sections, notes, shopping) = ([], [], null);
        if (plan is null) return;
        var order = PlanOrder.Of(plan, family);
        PlanSectionViewModel Section(string title, string? targets, IReadOnlyList<PlanStep> steps) =>
            new(title, targets, [.. steps.Select(step => new PairingViewModel(step, family, (pairing, isDone) => store.SetDone(family, pairing, isDone)))]);
        sections =
        [
            .. order.Groups.Select(group => Section(group.Generation > 0 ? $"Petits en génération {group.Generation}" : "Petit visé inconnu", string.Join(", ", group.Targets.Select(target => $"{target.Count} {target.Name}")), group.Steps)),
            .. order.FinalSteps.Count > 0 ? [Section("Dernier accouplement, puis brisage des deux parents", null, order.FinalSteps)] : Array.Empty<PlanSectionViewModel>(),
        ];

        shopping = ShoppingOf(plan.Rebalance);
        List<object> cards = [];
        if (plan.Pairings.Count == 0) cards.Add(new PlanRemark("Aucune reproduction utile avec cette étable pour l’instant."));
        if (plan.Unmatched > 0) cards.Add(new PlanRemark($"{BreedingText.Counted(plan.Unmatched, "tentative")} du plan sans monture libre pour la faire : recalcule après les naissances."));
        if (plan.Rebalance.Count > 0 || plan.RebalanceNote is not null)
        {
            cards.Add(new AddedG1s(plan.RebalanceNote is { } note ? French.WithCurlyApostrophes(note) : null, [.. plan.Rebalance.Select(line => new AddedG1(family.Colour(line.NodeId)?.Label ?? line.NodeId, CountText(line.Females), CountText(line.Males), French.WithCurlyApostrophes(line.Why)))]));
        }
        if (plan.Impures.Count > 0) cards.Add(new ImpureG1s($"G1 impures au repos ({plan.Impures.Count})", [.. plan.Impures.Select(impure => MountNameViewModel.Of(impure.Code, family))]));
        notes = cards;
    }

    private void ShowRows()
    {
        List<object> shown = shopping is null ? [] : [shopping];
        foreach (var section in sections)
        {
            shown.Add(section);
            var pairings = section.Pairings.Where(pairing => !HidesDone || !pairing.IsDone).ToList();
            if (pairings.Count > 0) shown.AddRange(pairings);
            else shown.Add(section.AllDone);
        }
        shown.AddRange(notes);
        KeyedRows.Match(Rows, shown, RowIdentity.Of, RowIdentity.Of, row => row, (_, _) => { });
    }

    private G1Shopping? ShoppingOf(IReadOnlyList<G1ToAdd> wanted)
    {
        if (wanted.Sum(line => line.Females + line.Males) is not (> 0 and var total)) return null;
        return new($"{total} G1 à capturer", [.. wanted.Where(line => line.Females + line.Males > 0).Select(line => new CapturedG1(family.Colour(line.NodeId)?.Label ?? line.NodeId, string.Join("  ", new[] { (Count: line.Females, Sign: "♀"), (Count: line.Males, Sign: "♂") }.Where(sex => sex.Count > 0).Select(sex => $"{sex.Count} {sex.Sign}"))))]);
    }

    private static string CountText(int count) => count > 0 ? $"{count}" : "–";

    private readonly record struct RowIdentity(object Row)
    {
        public static RowIdentity Of(object row) => new(row);

        public bool Equals(RowIdentity other) => ReferenceEquals(Row, other.Row);

        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Row);
    }
}
