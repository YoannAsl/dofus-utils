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

    public void Explain(string shortcut, bool isShortcutTaken, bool wasRefused, SpellGuide? guide) =>
        Message = isShortcutTaken ? $"{shortcut} est déjà pris par une autre application."
            : wasRefused ? $"Ta case doit être sur le sol de la salle. Mets la souris dessus, puis fais {shortcut}."
            : fight.Player is null ? $"Mets la souris sur ta case, puis fais {shortcut}. La grille doit suivre les cases du sol."
            : guide is { } spell && Problems(spell) is { Length: > 0 } problems ? problems
            : $"Refais {shortcut} si tu changes de case.";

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
