namespace AtelierDofus.Core.MultiAccount;

public enum SwitchResult
{
    None,
    Switched,
    Refused,
    RoundOver,
}

public sealed class AccountSwitcher
{
    private readonly IGameWindows windows;
    private readonly AccountRoster roster;
    private readonly ClickModeLog log;
    private ClickRound? round;
    private ClickGesture gesture = new();
    private nint lastActive;
    private nint clicked;
    private (int X, int Y) point;
    private nint frontBeforeClick;
    private (nint Window, nint Front) shown;

    public AccountSwitcher(IGameWindows windows, AccountRoster roster, ClickModeLog log)
    {
        this.windows = windows;
        this.roster = roster;
        this.log = log;
    }

    public IReadOnlyList<Account> Accounts => roster.Accounts;
    public bool IsRoundOn => round is not null;
    public int RoundClicks => round?.Clicks ?? 0;
    public nint VisibleWindow => shown.Window != 0 && shown.Front == windows.Front ? shown.Window : windows.Front;
    public bool IsGameInFront => PlaceOf(windows.Front) >= 0;

    public void Refresh()
    {
        roster.Update(windows.Open());
        if (IsGameInFront) lastActive = windows.Front;
        if (shown.Front != windows.Front || PlaceOf(shown.Window) < 0) shown = default;
    }

    public bool CanMove(Account account, int step) => roster.CanMove(account, step);

    public void Move(Account account, int step) => roster.Move(account, step);

    public SwitchResult Step(int step)
    {
        Refresh();
        if (Accounts.Count == 0) return SwitchResult.None;
        var place = PlaceOf(VisibleWindow);
        var target = place >= 0 ? (place + step + Accounts.Count) % Accounts.Count : Math.Max(0, PlaceOf(lastActive));
        return BringForward(Accounts[target].Window);
    }

    public SwitchResult GoTo(int place)
    {
        Refresh();
        return place < Accounts.Count ? BringForward(Accounts[place].Window) : SwitchResult.None;
    }

    public SwitchResult GoTo(string character) => GoToFirst(account => account.Character == character);

    public SwitchResult GoTo(Account wanted) => GoToFirst(account => account.Window == wanted.Window);

    private SwitchResult GoToFirst(Func<Account, bool> isWanted)
    {
        Refresh();
        return Accounts.FirstOrDefault(isWanted) is { } account ? BringForward(account.Window) : SwitchResult.None;
    }

    public bool StartRound()
    {
        Refresh();
        log.Start($"Début : {Accounts.Count} fenêtre(s), {Front()}");
        if (Accounts.Count < 2)
        {
            StopRound();
            return false;
        }
        (round, gesture, clicked, shown) = (new(), new(), 0, default);
        return true;
    }

    public void StopRound()
    {
        (round, clicked) = (null, 0);
        log.Note("Fin");
        log.Stop();
    }

    public void NoteInjected(bool isDown) => log.Note($"{(isDown ? "Bouton enfoncé" : "Bouton relâché")} : ignoré, clic fait par un logiciel");

    public void Press(int x, int y)
    {
        if (!IsRoundOn) return;
        Refresh();
        var window = windows.GameAreaAt(x, y);
        var place = PlaceOf(window);
        log.Note(place >= 0 ? $"Bouton enfoncé : fenêtre {place + 1}" : "Bouton enfoncé : ignoré, pas sur une fenêtre du jeu");
        frontBeforeClick = windows.Front;
        gesture.Press(place >= 0 ? window : 0, x, y);
    }

    public bool Release(int x, int y)
    {
        if (!IsRoundOn) return false;
        var wasPressed = gesture.IsPressed;
        var window = gesture.Release(x, y);
        log.Note($"Bouton relâché : {(window != 0 ? "clic" : wasPressed ? "ignoré, glissement" : "ignoré")}");
        if (window != 0) (clicked, point) = (window, (x, y));
        return clicked != 0;
    }

    public SwitchResult FinishClick()
    {
        if (round is null || clicked == 0) return SwitchResult.None;
        var window = clicked;
        clicked = 0;
        Refresh();
        var isInFront = windows.WaitForFront(window);
        if (!isInFront && (windows.Front == 0 || windows.Front == frontBeforeClick))
        {
            log.Note($"Clic pas compté : la fenêtre {PlaceOf(window) + 1} n’est pas passée devant, {Front()}");
            return SwitchResult.None;
        }
        var (next, isOver) = round.After(window, Games);
        var isRefused = false;
        if (!isInFront) log.Note($"Pas de changement : clic sur la fenêtre {PlaceOf(window) + 1}, mais {Front()}");
        else if (next == 0) log.Note("Pas de changement : la première fenêtre est fermée");
        else
        {
            log.Note($"Passage à la fenêtre {PlaceOf(next) + 1}");
            isRefused = !windows.Show(next, Games, point.X, point.Y);
            if (!isRefused) shown = (next, windows.Front);
        }
        log.Note($"Résultat : {Front()}, {UnderThePointer()}");
        if (isOver || isRefused) StopRound();
        return isRefused ? SwitchResult.Refused
            : isOver ? SwitchResult.RoundOver
            : isInFront ? SwitchResult.Switched
            : SwitchResult.None;
    }

    private SwitchResult BringForward(nint window)
    {
        var isCovered = window == windows.Front && window != VisibleWindow;
        if (!(isCovered ? windows.Show(window, Games, point.X, point.Y) : windows.BringForward(window))) return SwitchResult.Refused;
        (lastActive, shown) = (window, default);
        return SwitchResult.Switched;
    }

    private nint[] Games => [.. Accounts.Select(account => account.Window)];

    private string Front() => windows.Front is var front && front == 0 ? "aucune fenêtre devant"
        : PlaceOf(front) is var place and >= 0 ? $"fenêtre {place + 1} devant"
        : "autre programme devant";

    private string UnderThePointer() => PlaceOf(windows.GameAreaAt(point.X, point.Y)) is var place and >= 0 ? $"fenêtre {place + 1} sous le clic" : "aucune fenêtre du jeu sous le clic";

    private int PlaceOf(nint window) => Accounts.Select(account => account.Window).ToList().IndexOf(window);
}
