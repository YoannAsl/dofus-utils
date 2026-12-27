using AtelierDofus.Core.Harebourg;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class LifeRangeViewModel(LifeRange range, string label, Action<LifeRange> choose) : ObservableObject
{
    public LifeRange Range { get; } = range;
    public string Label { get; } = label;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [RelayCommand]
    private void Choose() => choose(Range);
}

public sealed partial class HarebourgPanelViewModel : ObservableObject
{
    private HarebourgFight fight = new();

    public HarebourgPanelViewModel()
    {
        Ranges =
        [
            new(LifeRange.From100To90, "100 à 90 %", StartTurn),
            new(LifeRange.From89To75, "89 à 75 %", StartTurn),
            new(LifeRange.From74To45, "74 à 45 %", StartTurn),
            new(LifeRange.From44To30, "44 à 30 %", StartTurn),
            new(LifeRange.From29To0, "29 à 0 %", StartTurn),
        ];
        Refresh();
    }

    public event Action? Changed;

    public IReadOnlyList<LifeRangeViewModel> Ranges { get; }

    [ObservableProperty]
    public partial string HitsText { get; private set; } = "";

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    public void Follow(HarebourgFight followed)
    {
        fight = followed;
        Refresh();
    }

    public void Explain(string shortcut, bool isShortcutTaken, bool findsPlayer, bool wasRefused, SpellGuide? guide)
    {
        var byHand = isShortcutTaken ? $"{shortcut} est déjà pris par une autre application." : $"Fais {shortcut}, la souris sur ta case.";
        Message = wasRefused ? $"Ta case doit être sur le sol.\n{byHand}"
            : guide is { } spell && Problems(spell) is { Length: > 0 } problems ? problems
            : !findsPlayer ? $"Ta case ne peut pas être trouvée toute seule.\n{byHand}"
            : fight.Player is null ? "Ta case sera trouvée quand ton tour commencera."
            : $"MOI est mal placé ?\n{byHand}";
    }

    private static string Problems(SpellGuide guide) => string.Join('\n', new[]
    {
        PlaceOf(guide.Landing) is { } landing ? $"Viser ici : échec critique, le sort part {landing}." : null,
        PlaceOf(guide.Aim) is { } aim ? $"Toucher ici : impossible, il faudrait viser {aim}." : null,
    }.OfType<string>());

    private static string? PlaceOf(RoomCell cell) => HarebourgRoom.GroundAt(cell) switch
    {
        Ground.Outside => "hors de la salle",
        Ground.Wall => "dans un mur",
        Ground.Hole => "dans un trou",
        _ => null,
    };

    private void StartTurn(LifeRange range) => Change(() => fight.StartTurn(range));

    [RelayCommand]
    private void AddHit() => Change(fight.AddMeleeHit);

    [RelayCommand]
    private void ClearHits() => Change(fight.ClearMeleeHits);

    private void Change(Action change)
    {
        change();
        Refresh();
        Changed?.Invoke();
    }

    private void Refresh()
    {
        foreach (var range in Ranges) range.IsCurrent = range.Range == fight.Life;
        HitsText = $"Coups càc : {fight.MeleeHits}";
    }
}
