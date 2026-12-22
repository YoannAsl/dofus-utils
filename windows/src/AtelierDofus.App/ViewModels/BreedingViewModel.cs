using AtelierDofus.App.Capture;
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

public sealed partial class BreedingViewModel : ObservableObject, IReadsSeveralImages, IDisposable
{
    private readonly Dictionary<MountFamily, FamilyPages> pages;
    private readonly Notifications notifications;
    private readonly Func<string, bool> copy;

    public BreedingViewModel(StableStore stables, PriceStore prices, PriceBook book, IScreenTextReader reader, Notifications notifications, IBirthWatch watch, Func<string, bool> copy)
    {
        this.notifications = notifications;
        this.copy = copy;
        Names = new(new(stables, copy), watch, notifications);
        Names.PropertyChanged += (_, _) => ShowQueued();
        Fuels = new(prices, book);
        pages = MountFamily.All.ToDictionary(family => family, family =>
        {
            var stable = new StableViewModel(family, stables, reader, notifications, () => ShowPlanOf(family));
            return new FamilyPages(stable, new(family, stables, stable), new(family));
        });
        Family = MountFamily.Dragodinde;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Stable), nameof(Plan), nameof(Couples))]
    public partial MountFamily Family { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Description))]
    public partial BreedingTab Tab { get; set; }

    public StableViewModel Stable => pages[Family].Stable;
    public PlanViewModel Plan => pages[Family].Plan;
    public CouplesViewModel Couples => pages[Family].Couples;
    public NamesToPasteViewModel Names { get; }
    public FuelsViewModel Fuels { get; }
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
    private void CopyName(MountNameViewModel name)
    {
        var isCopied = copy(name.Name);
        notifications.Show(isCopied ? $"Nom copié · {name.Name}" : "Le presse-papiers est occupé, réessaie.");
        if (isCopied) Names.Follow(name);
    }

    public void Dispose() => Names.Dispose();

    partial void OnFamilyChanged(MountFamily value)
    {
        Names.Use(value);
        ShowQueued();
    }

    private void ShowQueued()
    {
        foreach (var (family, page) in pages) page.Plan.Show(family == Family ? Names.Queued : null);
    }

    private void ShowPlanOf(MountFamily family)
    {
        if (Family == family && Tab == BreedingTab.Stable) Tab = BreedingTab.Plan;
    }

    private sealed record FamilyPages(StableViewModel Stable, PlanViewModel Plan, CouplesViewModel Couples);
}
