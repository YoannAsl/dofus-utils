using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed record Section(string Label, string Glyph, object Page);

public sealed partial class ShellViewModel : ObservableObject
{
    private const string WatchSetting = "surveillance-hdv";
    private const string HuntSetting = "suivi-chasses";

    private readonly SettingsStore settings;
    private readonly AuctionWatchService watch;

    public ShellViewModel(IReadOnlyList<Section> sections, ReviewsViewModel reviews, Notifications notifications, SettingsStore settings, AuctionWatchService watch)
    {
        Sections = sections;
        Current = sections[0];
        Reviews = reviews;
        Notifications = notifications;
        this.settings = settings;
        this.watch = watch;
        watch.StatusChanged += _ => System.Windows.Application.Current?.Dispatcher.InvokeAsync(() => {
            OnPropertyChanged(nameof(WatchStatusText));
            OnPropertyChanged(nameof(HuntText));
        });
        var watchesByDefault = settings.ReadFlag(WatchSetting, fallback: true);
        IsFollowingHunts = settings.ReadFlag(HuntSetting, fallback: watchesByDefault);
        IsWatching = watchesByDefault;
    }

    public event Action<GameItem>? LeavingForItem;
    public event Action? CameBack;

    public IReadOnlyList<Section> Sections { get; }
    public ReviewsViewModel Reviews { get; }
    public Notifications Notifications { get; }

    [ObservableProperty]
    public partial Section Current { get; set; }

    [ObservableProperty]
    public partial bool IsWatching { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HuntText))]
    public partial bool IsFollowingHunts { get; set; }

    public string HuntText => $"Suivre les chasses au trésor : {(IsFollowingHunts ? $"activé{Environment.NewLine}{WatchStatusText}" : "désactivé")}";

    public string WatchStatusText => watch.Status switch
    {
        WatchStatus.Watching => "Dofus est surveillé",
        WatchStatus.WaitingForDofus => "En attente de Dofus au premier plan",
        WatchStatus.Failing => "L’écran n’a pas pu être lu, nouvel essai…",
        _ => "Surveillance arrêtée",
    };

    [RelayCommand]
    private void OpenItem(GameItem item)
    {
        var from = Current;
        var section = Sections.First(section => section.Page is PricesViewModel);
        var prices = (PricesViewModel)section.Page;
        if (from == section)
        {
            prices.OpenFromDetail(item);
            return;
        }
        LeavingForItem?.Invoke(item);
        prices.OpenFrom(from.Label, item, () =>
        {
            Current = from;
            CameBack?.Invoke();
        });
        Current = section;
    }

    partial void OnIsWatchingChanged(bool value)
    {
        settings.Write(WatchSetting, value.ToString());
        Watch();
    }

    partial void OnIsFollowingHuntsChanged(bool value)
    {
        settings.Write(HuntSetting, value.ToString());
        Watch();
    }

    private void Watch() => watch.Watch((IsWatching ? WatchTargets.AuctionHouse : WatchTargets.None) | (IsFollowingHunts ? WatchTargets.TreasureHunts : WatchTargets.None));
}
