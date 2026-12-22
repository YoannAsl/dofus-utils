using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtelierDofus.App.ViewModels;

public sealed record ColourCode(string Code, string Colour);

public sealed partial class ParentNameViewModel(MountFamily family, Sex sex) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Mount), nameof(Note), nameof(IsWrong))]
    public partial string Text { get; set; } = "";

    public Mount? Mount => MountNames.Parse(Text, family) is { } mount && mount.Sex == sex ? mount : null;
    public bool IsWrong => Text.Length > 0 && Mount is null;
    public string Note
    {
        get
        {
            if (Text.Length == 0) return "Nom de 13 lettres de la monture.";
            if (MountNames.Parse(Text, family) is not { } mount) return "Nom illisible.";
            return mount.Sex == sex ? mount.Description : $"{mount.Description} — ce n’est pas {(sex == Sex.Male ? "un mâle" : "une femelle")}.";
        }
    }
}

public sealed partial class CouplesViewModel : ObservableObject
{
    private readonly MountFamily family;
    private MountColour colour;
    private MountColour firstParent;
    private MountColour secondParent;

    public CouplesViewModel(MountFamily family)
    {
        this.family = family;
        Father = new(family, Sex.Male);
        Mother = new(family, Sex.Female);
        Father.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Outcomes));
        Mother.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Outcomes));
        Colours = [.. family.Colours.OrderBy(colour => colour.Generation).ThenBy(colour => colour.Label, French.Alphabetical)];
        Codes = [.. family.Codes.Select(colour => new ColourCode(colour.Code!, colour.Label))];
        colour = family.Colours.First(colour => colour.Generation == 2);
        (firstParent, secondParent) = (colour.Recipes[0].First, colour.Recipes[0].Second);
    }

    public ParentNameViewModel Father { get; }
    public ParentNameViewModel Mother { get; }
    public IReadOnlyList<MountColour> Colours { get; }
    public IReadOnlyList<ColourCode> Codes { get; }

    public MountColour? Colour
    {
        get => colour;
        set
        {
            if (value is not null && value != colour)
            {
                colour = value;
                if (value.Recipes is [var recipe, ..]) (firstParent, secondParent) = (recipe.First, recipe.Second);
                IsWild = value.Recipes.Count == 0;
            }
            OnPropertyChanged(string.Empty);
        }
    }

    public MountColour? FirstParent
    {
        get => firstParent;
        set
        {
            firstParent = value ?? firstParent;
            OnPropertyChanged(string.Empty);
        }
    }

    public MountColour? SecondParent
    {
        get => secondParent;
        set
        {
            secondParent = value ?? secondParent;
            OnPropertyChanged(string.Empty);
        }
    }

    public string CodesTitle => $"Codes couleur des {family.Label.ToLowerInvariant()}s";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BuiltName), nameof(IsMale))]
    public partial bool IsFemale { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BuiltName), nameof(HasParents))]
    public partial bool IsWild { get; set; }

    public bool HasParents => !IsWild;

    public bool IsMale
    {
        get => !IsFemale;
        set => IsFemale = !value;
    }

    public MountNameViewModel BuiltName => MountNameViewModel.Of(MountNames.GameName(IsFemale ? Sex.Female : Sex.Male, colour, IsWild ? [] : [firstParent, secondParent]), family);

    public IReadOnlyList<BirthOutcomeViewModel> Outcomes => Father.Mount is { } father && Mother.Mount is { } mother
        ? [.. Offspring.Outcomes(father, mother).Select(outcome => BirthOutcomeViewModel.Of(outcome, family, isTarget: false))]
        : [];
}
