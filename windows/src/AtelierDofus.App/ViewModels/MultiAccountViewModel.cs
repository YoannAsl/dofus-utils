using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using AtelierDofus.App.Platform;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed record ShortcutHint(string Keys, bool IsTaken)
{
    public string Description => IsTaken ? $"{Keys}, déjà pris" : Keys;
}

public sealed partial class AccountRowViewModel(Account account) : ObservableObject
{
    public const nint NotOpen = 0;

    public Account Account { get; } = account;
    public string Name { get; } = account.Character ?? "Aucun personnage connecté";
    public bool IsOpen { get; } = account.Window != NotOpen;
    public string Description => IsOpen ? Name : $"{Name}, pas ouvert";
    public bool CanBeOrdered => IsOpen && Account.Character is not null;

    [ObservableProperty]
    public partial ShortcutHint? Shortcut { get; set; }

    [ObservableProperty]
    public partial string? Reading { get; set; }

    [ObservableProperty]
    public partial bool IsRefused { get; set; }

    [ObservableProperty]
    public partial bool CanMoveUp { get; set; }

    [ObservableProperty]
    public partial bool CanMoveDown { get; set; }
}

public sealed partial class MultiAccountViewModel : ObservableObject, IDisposable
{
    private const string ClickModeName = "Tour de clics";
    private static readonly TimeSpan TimeForTheGameToSeeTheClick = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan BannerPace = TimeSpan.FromMilliseconds(250);

    private readonly AccountSwitcher switcher;
    private readonly AccountShortcuts shortcuts = new();
    private readonly FrontWindowWatch front = new();
    private readonly MouseClicks clicks;
    private readonly ClickModeBanner banner = new();
    private readonly CaptureOverlay overlay;
    private readonly Action openSettings;
    private readonly DispatcherTimer afterClick = new(DispatcherPriority.Input) { Interval = TimeForTheGameToSeeTheClick };
    private readonly DispatcherTimer bannerTimer = new() { Interval = BannerPace };
    private PixelRect? gameArea;

    public MultiAccountViewModel(MultiAccountOptions options, AccountSwitcher switcher, ItemFinderViewModel finder, CaptureOverlay overlay, Dispatcher dispatcher, Action openSettings)
    {
        Options = options;
        this.openSettings = openSettings;
        this.switcher = switcher;
        Finder = finder;
        this.overlay = overlay;
        clicks = new(button => dispatcher.InvokeAsync(() => OnLeftButton(button), DispatcherPriority.Input));
        afterClick.Tick += (_, _) => FinishClick();
        bannerTimer.Tick += (_, _) => ShowBanner();
        front.Changed += Refresh;
        shortcuts.Pressed += OnShortcut;
        options.PropertyChanged += OnOptionChanged;
        finder.ReadingsChanged += ShowAccounts;
        Refresh();
    }

    public MultiAccountOptions Options { get; }

    public ItemFinderViewModel Finder { get; }

    public ObservableCollection<AccountRowViewModel> Accounts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsShortcuts))]
    public partial bool HasOpenWindow { get; private set; }

    public bool ShowsShortcuts => HasOpenWindow && Options.HasShortcuts;

    [ObservableProperty]
    public partial bool CanReorder { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReorderAction))]
    public partial bool IsReordering { get; private set; }

    public string ReorderAction => IsReordering ? "Terminé" : "Réordonner";

    [ObservableProperty]
    public partial ShortcutHint? NextShortcut { get; private set; }

    [ObservableProperty]
    public partial ShortcutHint? PreviousShortcut { get; private set; }

    [ObservableProperty]
    public partial ShortcutHint? ClickModeShortcut { get; private set; }

    [ObservableProperty]
    public partial string? SwitchingShortcutRemedy { get; private set; }

    [ObservableProperty]
    public partial string? ClickModeShortcutRemedy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClickModeAction))]
    public partial bool IsClickModeOn { get; private set; }

    [ObservableProperty]
    public partial string? ClickModeStatus { get; private set; }

    public string ClickModeAction => IsClickModeOn ? "Arrêter" : "Démarrer";

    public void Refresh()
    {
        switcher.Refresh();
        shortcuts.Hold(Options.HasShortcuts, switcher.IsGameInFront);
        (NextShortcut, PreviousShortcut, ClickModeShortcut) = (HintOf(AccountShortcuts.Next), HintOf(AccountShortcuts.Previous), HintOf(AccountShortcuts.ClickMode));
        SwitchingShortcutRemedy = shortcuts.RemedyFor([AccountShortcuts.Next, AccountShortcuts.Previous, .. AccountShortcuts.Direct]);
        ClickModeShortcutRemedy = shortcuts.RemedyFor(AccountShortcuts.ClickMode);
        ShowAccounts();
        Finder.ShowOpenCharacters();
    }

    public void Dispose()
    {
        StopClickMode();
        Options.PropertyChanged -= OnOptionChanged;
        Finder.ReadingsChanged -= ShowAccounts;
        front.Dispose();
        clicks.Dispose();
        shortcuts.Dispose();
    }

    private void OnOptionChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName != nameof(MultiAccountOptions.HasShortcuts)) return;
        Refresh();
        OnPropertyChanged(nameof(ShowsShortcuts));
    }

    [RelayCommand]
    private void OpenSettings() => openSettings();

    [RelayCommand]
    private void Open(AccountRowViewModel row)
    {
        var result = switcher.GoTo(row.Account);
        Refresh();
        foreach (var other in Accounts) other.IsRefused = other == row && result == SwitchResult.Refused;
    }

    [RelayCommand]
    private void ToggleReordering() => IsReordering = !IsReordering;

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
        var open = switcher.Accounts.Select(account => account.Character).OfType<string>().ToHashSet();
        var closed = Finder.KnownCharacters.Where(character => !open.Contains(character)).Order(French.Alphabetical).Select(character => new Account(AccountRowViewModel.NotOpen, character));
        KeyedRows.Match(Accounts, [.. switcher.Accounts, .. closed], row => row.Account, account => account, account => new(account), (_, _) => { });
        foreach (var (place, row) in Accounts.Index())
        {
            row.Shortcut = row.IsOpen && AccountShortcuts.Direct.ElementAtOrDefault(place) is { } shortcut ? HintOf(shortcut) : null;
            row.Reading = row.Account.Character is { } character ? Finder.ReadingOf(character) : null;
            row.IsRefused &= !switcher.IsGameInFront;
            row.CanMoveUp = switcher.CanMove(row.Account, -1);
            row.CanMoveDown = switcher.CanMove(row.Account, 1);
        }
        HasOpenWindow = switcher.Accounts.Count > 0;
        CanReorder = open.Count > 1;
        IsReordering &= CanReorder;
    }

    private ShortcutHint? HintOf(Shortcut shortcut) => Options.HasShortcuts ? new(shortcut.Label, shortcuts.IsTaken(shortcut)) : null;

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
            EndClickMode("Ouvre au moins deux fenêtres Dofus.");
            return;
        }
        if (!clicks.Start())
        {
            EndClickMode("Windows n’a pas laissé l’application suivre tes clics.");
            return;
        }
        IsClickModeOn = true;
        ClickModeStatus = "En cours : clique dans Dofus.";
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
        Tell(ClickModeName, reason);
    }

    private void OnLeftButton(LeftButton button)
    {
        if (!IsClickModeOn) return;
        if (button.IsInjected)
        {
            switcher.NoteInjected(button.IsDown);
            return;
        }
        afterClick.Stop();
        if (button.IsDown) switcher.Press(button.X, button.Y);
        else if (switcher.Release(button.X, button.Y)) afterClick.Start();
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
        if (!switcher.IsGameInFront || DofusWindow.Of(switcher.VisibleWindow) is not { } window)
        {
            banner.Hide();
            return;
        }
        banner.ShowOver(window.ClientArea, $"{ClickModeName} · {Math.Min(switcher.RoundClicks + 1, switcher.Accounts.Count)} sur {switcher.Accounts.Count}");
    }

    private void NoteGameArea() => gameArea = DofusWindow.Of(switcher.VisibleWindow)?.ClientArea ?? gameArea;

    private void Tell(string heading, string details)
    {
        if (DofusWindow.Of(switcher.VisibleWindow)?.ClientArea is { } area) gameArea = area;
        else if (NativeMethods.GetForegroundWindow() != 0 && !switcher.IsGameInFront) return;
        if (gameArea is { } place) overlay.ShowMessage(heading, details, place, null);
    }
}
