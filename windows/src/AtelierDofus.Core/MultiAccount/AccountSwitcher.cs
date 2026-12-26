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
    private ClickRound? round;
    private ClickGesture gesture = new();
    private nint lastActive;
    private nint clicked;

    public AccountSwitcher(IGameWindows windows, AccountRoster roster)
    {
        this.windows = windows;
        this.roster = roster;
    }

    public IReadOnlyList<Account> Accounts => roster.Accounts;
    public bool IsRoundOn => round is not null;
    public int RoundClicks => round?.Clicks ?? 0;
    public bool IsGameInFront => PlaceOf(windows.Front) >= 0;

    public void Refresh()
    {
        roster.Update(windows.Open());
        if (IsGameInFront) lastActive = windows.Front;
    }

    public bool CanMove(Account account, int step) => roster.CanMove(account, step);

    public void Move(Account account, int step) => roster.Move(account, step);

    public SwitchResult Step(int step)
    {
        Refresh();
        if (Accounts.Count == 0) return SwitchResult.None;
        var place = PlaceOf(windows.Front);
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
        if (Accounts.Count < 2) return false;
        (round, gesture, clicked) = (new(), new(), 0);
        return true;
    }

    public void StopRound() => (round, clicked) = (null, 0);

    public void Press(int x, int y)
    {
        if (!IsRoundOn) return;
        Refresh();
        var window = windows.GameAreaAt(x, y);
        gesture.Press(PlaceOf(window) >= 0 ? window : 0, x, y);
    }

    public bool Release(int x, int y)
    {
        if (!IsRoundOn) return false;
        if (gesture.Release(x, y) is var window and not 0) clicked = window;
        return clicked != 0;
    }

    public SwitchResult FinishClick()
    {
        if (round is null || clicked == 0) return SwitchResult.None;
        var window = clicked;
        clicked = 0;
        Refresh();
        var (next, isOver) = round.After(window, [.. Accounts.Select(account => account.Window)]);
        var result = windows.Front == window && next != 0 ? BringForward(next) : SwitchResult.None;
        if (isOver || result == SwitchResult.Refused) StopRound();
        return isOver && result != SwitchResult.Refused ? SwitchResult.RoundOver : result;
    }

    private SwitchResult BringForward(nint window)
    {
        if (!windows.BringForward(window)) return SwitchResult.Refused;
        lastActive = window;
        return SwitchResult.Switched;
    }

    private int PlaceOf(nint window) => Accounts.Select(account => account.Window).ToList().IndexOf(window);
}
