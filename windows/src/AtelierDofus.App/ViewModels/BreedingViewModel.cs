using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public enum BreedingTab
{
    Stable,
    Plan,
    Couples,
    Fuels,
}

public sealed partial class BreedingViewModel : ObservableObject, IReadsSeveralImages
{
    private readonly Dictionary<MountFamily, FamilyPages> pages;

    public BreedingViewModel(StableStore stables, IScreenTextReader reader, Notifications notifications)
    {
        pages = MountFamily.All.ToDictionary(family => family, family => new FamilyPages(new(family, stables, reader, notifications, () => ShowPlanOf(family)), new(family, stables)));
        Family = MountFamily.Dragodinde;
    }

    public event Action<string>? CopyRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Stable), nameof(Plan))]
    public partial MountFamily Family { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Description))]
    public partial BreedingTab Tab { get; set; }

    public StableViewModel Stable => pages[Family].Stable;
    public PlanViewModel Plan => pages[Family].Plan;
    public bool ReadsImagesNow => Tab is BreedingTab.Stable or BreedingTab.Plan;

    public string Description => Tab switch
    {
        BreedingTab.Stable => "Les montures fécondes, sous leur nom de 13 lettres (onglet Couples pour les renommer).",
        BreedingTab.Plan => "Les couples à former pour avancer dans l’arbre, et les G1 à capturer.",
        BreedingTab.Couples => "Les naissances possibles d’un couple, et le nom à donner à chaque monture.",
        _ => "Le coût du palier compte les unités entières pour passer du plafond précédent à celui du carburant.",
    };

    public Task ReadImagesAsync(IEnumerable<PixelImage> images)
    {
        Tab = BreedingTab.Stable;
        return Stable.ReadImagesAsync(images);
    }

    [RelayCommand]
    private void CopyName(MountNameViewModel name) => CopyRequested?.Invoke(name.Name);

    private void ShowPlanOf(MountFamily family)
    {
        if (Family == family && Tab == BreedingTab.Stable) Tab = BreedingTab.Plan;
    }

    private sealed record FamilyPages(StableViewModel Stable, PlanViewModel Plan);
}
