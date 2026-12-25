using System.Collections.ObjectModel;
using System.Windows.Threading;
using AtelierDofus.App.Platform;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class AccountRowViewModel(Account account) : ObservableObject
{
    public Account Account { get; } = account;
    public string Name { get; } = account.Character ?? "Aucun personnage connecté";

    [ObservableProperty]
    public partial string? Shortcut { get; set; }

    [ObservableProperty]
    public partial bool CanMoveUp { get; set; }

    [ObservableProperty]
    public partial bool CanMoveDown { get; set; }
}

public sealed partial class MultiAccountViewModel : ObservableObject, IDisposable
{
    private const string ShortcutsSetting = "raccourcis-multicompte";
    private static readonly TimeSpan TimeForTheGameToSeeTheClick = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan BannerPace = TimeSpan.FromMilliseconds(250);

    private readonly SettingsStore settings;
    private readonly AccountSwitcher switcher;
    private readonly AccountShortcuts shortcuts = new();
    private readonly FrontWindowWatch front = new();
    private readonly MouseClicks clicks;
    private readonly ClickModeBanner banner = new();
    private readonly CaptureOverlay overlay;
    private readonly DispatcherTimer afterClick = new(DispatcherPriority.Input) { Interval = TimeForTheGameToSeeTheClick };
    private readonly DispatcherTimer bannerTimer = new() { Interval = BannerPace };
    private PixelRect? gameArea;

    public MultiAccountViewModel(SettingsStore settings, AccountSwitcher switcher, ItemFinderViewModel finder, CaptureOverlay overlay, Dispatcher dispatcher)
    {
        this.settings = settings;
        this.switcher = switcher;
        Finder = finder;
        this.overlay = overlay;
        clicks = new((isDown, x, y) => dispatcher.InvokeAsync(() => OnLeftButton(isDown, x, y), DispatcherPriority.Input));
        afterClick.Tick += (_, _) => FinishClick();
        bannerTimer.Tick += (_, _) => ShowBanner();
        front.Changed += Refresh;
        shortcuts.Pressed += OnShortcut;
        HasShortcuts = settings.ReadFlag(ShortcutsSetting, fallback: true);
        Refresh();
    }

    public ItemFinderViewModel Finder { get; }

    public ObservableCollection<AccountRowViewModel> Accounts { get; } = [];

    [ObservableProperty]
    public partial bool HasShortcuts { get; set; }

    [ObservableProperty]
    public partial string? ShortcutProblem { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClickModeAction))]
    public partial bool IsClickModeOn { get; private set; }

    [ObservableProperty]
    public partial string? ClickModeStatus { get; private set; }

    public string ClickModeAction => IsClickModeOn ? "Arrêter" : "Démarrer";

    public void Refresh()
    {
        switcher.Refresh();
        shortcuts.Hold(HasShortcuts, switcher.IsGameInFront);
        ShortcutProblem = shortcuts.Problem;
        ShowAccounts();
    }

    public void Dispose()
    {
        StopClickMode();
        front.Dispose();
        clicks.Dispose();
        shortcuts.Dispose();
    }

    partial void OnHasShortcutsChanged(bool value)
    {
        settings.Write(ShortcutsSetting, value.ToString());
        Refresh();
    }

    [RelayCommand]
    private void MoveUp(AccountRowViewModel row) => Move(row, -1);

    [RelayCommand]
    private void MoveDown(AccountRowViewModel row) => Move(row, 1);

    [RelayCommand]
    private void ToggleClickMode()
    {
        if (IsClickModeOn)
        {
            StopClickMode();
            ClickModeStatus = null;
        }
        else StartClickMode();
    }

    private void Move(AccountRowViewModel row, int step)
    {
        switcher.Move(row.Account, step);
        ShowAccounts();
    }

    private void ShowAccounts()
    {
        KeyedRows.Match(Accounts, switcher.Accounts, row => row.Account, account => account, account => new(account), (_, _) => { });
        foreach (var (place, row) in Accounts.Index())
        {
            row.Shortcut = HasShortcuts ? AccountShortcuts.Direct.ElementAtOrDefault(place)?.Label : null;
            row.CanMoveUp = switcher.CanMove(row.Account, -1);
            row.CanMoveDown = switcher.CanMove(row.Account, 1);
        }
    }

    private void OnShortcut(Shortcut shortcut)
    {
        if (shortcut == AccountShortcuts.ClickMode)
        {
            ToggleClickMode();
            return;
        }
        NoteGameArea();
        var result = shortcut == AccountShortcuts.Next ? switcher.Step(1)
            : shortcut == AccountShortcuts.Previous ? switcher.Step(-1)
            : switcher.GoTo(AccountShortcuts.Direct.ToList().IndexOf(shortcut));
        if (result == SwitchResult.Refused) Tell("Windows a refusé de changer de fenêtre", "Clique sur la fenêtre que tu veux.");
    }

    private void StartClickMode()
    {
        NoteGameArea();
        if (!switcher.StartRound())
        {
            EndClickMode("Il faut au moins deux fenêtres Dofus.");
            return;
        }
        if (!clicks.Start())
        {
            EndClickMode("Windows n’a pas laissé l’application suivre tes clics.");
            return;
        }
        IsClickModeOn = true;
        ClickModeStatus = "Actif : clique dans une fenêtre Dofus.";
        bannerTimer.Start();
        ShowBanner();
    }

    private void StopClickMode()
    {
        clicks.Stop();
        afterClick.Stop();
        bannerTimer.Stop();
        switcher.StopRound();
        banner.Hide();
        IsClickModeOn = false;
    }

    private void EndClickMode(string reason)
    {
        StopClickMode();
        ClickModeStatus = reason;
        Tell("Clic puis fenêtre suivante", reason);
    }

    private void OnLeftButton(bool isDown, int x, int y)
    {
        if (!IsClickModeOn) return;
        afterClick.Stop();
        if (isDown) switcher.Press(x, y);
        else if (switcher.Release(x, y)) afterClick.Start();
    }

    private void FinishClick()
    {
        afterClick.Stop();
        NoteGameArea();
        switch (switcher.FinishClick())
        {
            case SwitchResult.RoundOver: EndClickMode("Tour terminé."); break;
            case SwitchResult.Refused: EndClickMode("Arrêté : Windows a refusé de changer de fenêtre."); break;
            default: ShowBanner(); break;
        }
    }

    private void ShowBanner()
    {
        if (!switcher.IsGameInFront || DofusWindow.InForeground() is not { } window)
        {
            banner.Hide();
            return;
        }
        banner.ShowOver(window.ClientArea, $"Clic puis fenêtre suivante · {Math.Min(switcher.RoundClicks + 1, Accounts.Count)} sur {Accounts.Count}");
    }

    private void NoteGameArea() => gameArea = DofusWindow.InForeground()?.ClientArea ?? gameArea;

    private void Tell(string heading, string details)
    {
        if (DofusWindow.InForeground()?.ClientArea is { } area) gameArea = area;
        else if (NativeMethods.GetForegroundWindow() != 0 && !switcher.IsGameInFront) return;
        if (gameArea is { } place) overlay.ShowMessage(heading, details, place, null);
    }
}
