using System.IO;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class MultiAccountTests : IDisposable
{
    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly Desktop desktop = new();
    private AccountSwitcher switcher;

    public MultiAccountTests()
    {
        database = data.Open();
        switcher = Restarted();
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Theory]
    [InlineData("Alba - Cra - 3.1.2.3 - Release", "Alba")]
    [InlineData("Alba-Rosa - Cra - 3.1.2.3 - Release", "Alba-Rosa")]
    [InlineData("Alba", "Alba")]
    [InlineData("Dofusine - Cra - 3.1.2.3 - Release", "Dofusine")]
    [InlineData("Dofus", null)]
    [InlineData("Dofus 3.1.2.3", null)]
    [InlineData("Dofus - 3.1.2.3 - Release", null)]
    [InlineData("Dofus Retro v1.40", null)]
    [InlineData(" - Release", null)]
    public void The_character_is_the_start_of_the_title(string title, string? character) => Assert.Equal(character, Account.CharacterIn(title));

    [Theory]
    [InlineData(1280, 720, true)]
    [InlineData(800, 500, true)]
    [InlineData(400, 720, false)]
    [InlineData(1280, 120, false)]
    public void A_small_window_is_not_a_client(int width, int height, bool isClient) => Assert.Equal(isClient, GameWindows.IsClientSize(width, height));

    [Fact]
    public void The_chosen_order_survives_a_restart_a_closed_character_and_a_new_one()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        switcher.Move(switcher.Accounts[2], -1);
        switcher.Move(switcher.Accounts[1], -1);
        Assert.Equal(["Cyan", "Alba", "Brune"], Names());

        switcher = Restarted();
        Open((12, "Brune"), (13, "Cyan"));
        Assert.Equal(["Cyan", "Brune"], Names());

        Open((14, "Doria"), (12, "Brune"), (15, "Alba"), (13, "Cyan"));
        Assert.Equal(["Cyan", "Alba", "Brune", "Doria"], Names());
    }

    [Fact]
    public void Moving_past_a_visible_account_ignores_the_closed_one_between_them()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        Open((1, "Alba"), (3, "Cyan"));
        switcher.Move(switcher.Accounts[0], 1);
        Assert.Equal(["Cyan", "Alba"], Names());
        Assert.False(switcher.CanMove(switcher.Accounts[1], 1));
    }

    [Fact]
    public void A_window_without_a_character_comes_last_and_takes_its_place_once_connected()
    {
        Open((1, "Alba"), (2, "Brune"));
        Open((3, "Dofus"), (1, "Dofus"), (2, "Brune"));
        Assert.Equal(["Brune", null, null], Names());
        Assert.False(switcher.CanMove(switcher.Accounts[1], -1));

        Open((3, "Dofus"), (2, "Brune"), (1, "Alba"));
        Assert.Equal(["Alba", "Brune", null], Names());

        switcher = Restarted();
        Open((3, "Doria"), (1, "Alba"));
        Assert.Equal(["Alba", "Doria"], Names());
    }

    [Fact]
    public void Windows_without_a_character_keep_their_places_when_one_comes_to_the_front()
    {
        Open((1, "Dofus"), (2, "Dofus"), (3, "Dofus"));
        Open((3, "Dofus"), (1, "Dofus"), (2, "Dofus"));
        Assert.Equal([1, 2, 3], switcher.Accounts.Select(account => account.Window));
    }

    [Fact]
    public void Next_and_previous_go_around_the_list()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = 3;
        Assert.Equal(SwitchResult.Switched, switcher.Step(1));
        Assert.Equal(1, desktop.Front);
        switcher.Step(-1);
        Assert.Equal(3, desktop.Front);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void From_another_program_both_shortcuts_go_back_to_the_last_account(int step)
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = 2;
        switcher.Refresh();
        desktop.Front = 99;
        switcher.Step(step);
        Assert.Equal(2, desktop.Front);
    }

    [Fact]
    public void A_direct_shortcut_goes_to_its_place_or_nowhere()
    {
        Open((1, "Alba"), (2, "Brune"));
        Assert.Equal(SwitchResult.Switched, switcher.GoTo(1));
        Assert.Equal(SwitchResult.None, switcher.GoTo(3));
        Assert.Equal(2, desktop.Front);
    }

    [Fact]
    public void A_character_is_brought_forward_by_name_only_while_it_is_open()
    {
        Open((1, "Alba"), (2, "Brune"));
        Assert.Equal((SwitchResult.Switched, 2), (switcher.GoTo("Brune"), desktop.Front));
        Open((1, "Alba"));
        Assert.Equal((SwitchResult.None, 1), (switcher.GoTo("Brune"), desktop.Front));
    }

    [Fact]
    public void Nothing_happens_without_a_game() => Assert.Equal(SwitchResult.None, switcher.Step(1));

    [Fact]
    public void One_click_in_each_window_ends_the_round_where_it_started()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = 2;
        Assert.True(switcher.StartRound());

        Assert.Equal((SwitchResult.Switched, 3), Click());
        Assert.Equal((SwitchResult.Switched, 1), Click());
        Assert.Equal((SwitchResult.RoundOver, 2), Click());
        Assert.False(switcher.IsRoundOn);
        Assert.Equal((SwitchResult.None, 2), Click());
    }

    [Fact]
    public void A_round_skips_a_window_already_clicked_out_of_order()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = 1;
        switcher.StartRound();
        Click();
        desktop.Front = 3;
        Assert.Equal((SwitchResult.Switched, 2), Click());
        Assert.Equal((SwitchResult.RoundOver, 1), Click());
    }

    [Fact]
    public void A_round_ends_when_a_window_closes_on_the_way()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = 1;
        switcher.StartRound();
        Click();
        Open((2, "Brune"));
        Assert.Equal((SwitchResult.RoundOver, 2), Click());
    }

    [Fact]
    public void A_drag_or_a_click_outside_the_game_does_not_switch()
    {
        Open((1, "Alba"), (2, "Brune"));
        desktop.Front = 1;
        switcher.StartRound();

        switcher.Press(100, 100);
        Assert.False(switcher.Release(160, 100));

        desktop.IsPointerInGame = false;
        Assert.Equal((SwitchResult.None, 1), Click());
        Assert.True(switcher.IsRoundOn);
    }

    [Fact]
    public void A_drag_right_after_a_click_does_not_lose_the_click()
    {
        Open((1, "Alba"), (2, "Brune"));
        desktop.Front = 1;
        switcher.StartRound();
        switcher.Press(100, 100);
        Assert.True(switcher.Release(101, 100));
        switcher.Press(100, 100);
        Assert.True(switcher.Release(300, 100));
        Assert.Equal(SwitchResult.Switched, switcher.FinishClick());
    }

    [Fact]
    public void A_click_does_not_take_the_player_away_from_the_window_they_just_chose()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = 1;
        switcher.StartRound();
        switcher.Press(100, 100);
        switcher.Release(100, 100);
        desktop.Front = 3;
        Assert.Equal((SwitchResult.None, 3), (switcher.FinishClick(), desktop.Front));
    }

    [Fact]
    public void A_round_works_when_the_next_window_is_only_raised()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = 1;
        desktop.OnlyRaises = true;
        switcher.StartRound();

        Assert.Equal((SwitchResult.Switched, 1), Click());
        Assert.Equal((2, 1), (switcher.VisibleWindow, switcher.RoundClicks));
        Assert.Equal((SwitchResult.Switched, 2), ClickAndActivate());
        Assert.Equal((3, 2), (switcher.VisibleWindow, switcher.RoundClicks));
        Assert.Equal((SwitchResult.RoundOver, 3), ClickAndActivate());
        Assert.Equal(1, switcher.VisibleWindow);
        desktop.Front = 2;
        Assert.Equal(2, switcher.VisibleWindow);
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(2, -1)]
    [InlineData(3, 1)]
    [InlineData(3, -1)]
    public void Next_and_previous_after_a_round_start_from_the_visible_account(int count, int step)
    {
        Open([.. new[] { (1, "Alba"), (2, "Brune"), (3, "Cyan") }.Take(count).Select(window => ((nint)window.Item1, window.Item2))]);
        desktop.Front = desktop.OnTop = 1;
        desktop.OnlyRaises = true;
        switcher.StartRound();
        for (var click = 0; click < count; click++) ClickAndActivate();
        Assert.Equal((1, count), (desktop.OnTop, desktop.Front));

        var expected = step == 1 ? 2 : count;
        Assert.Equal(SwitchResult.Switched, switcher.Step(step));
        Assert.Equal((expected, expected), (desktop.OnTop, switcher.VisibleWindow));
        Assert.Equal(SwitchResult.Switched, switcher.Step(-step));
        Assert.Equal(1, desktop.OnTop);
    }

    [Fact]
    public void A_window_the_player_brings_back_after_a_round_is_the_visible_one()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = desktop.OnTop = 1;
        desktop.OnlyRaises = true;
        switcher.StartRound();
        for (var click = 0; click < 3; click++) ClickAndActivate();

        desktop.Front = 2;
        switcher.Refresh();
        desktop.Front = 3;
        Assert.Equal((SwitchResult.Switched, 1), (switcher.Step(1), desktop.Front));
    }

    [Fact]
    public void A_click_counts_only_once_its_window_is_in_front()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = 1;
        desktop.OnlyRaises = true;
        switcher.StartRound();
        Click();
        Assert.Equal((SwitchResult.None, 1), Click());
        Assert.Equal((2, 1), (switcher.VisibleWindow, switcher.RoundClicks));
        Assert.Equal((SwitchResult.Switched, 2), ClickAndActivate());
    }

    [Fact]
    public void A_refusal_from_Windows_stops_the_round()
    {
        Open((1, "Alba"), (2, "Brune"));
        desktop.Front = 1;
        switcher.StartRound();
        desktop.Refuses = true;
        Assert.Equal((SwitchResult.Refused, 1), Click());
        Assert.False(switcher.IsRoundOn);
    }

    [Fact]
    public void The_log_of_a_round_says_what_happened_without_a_character_name()
    {
        Open((1, "Alba"), (2, "Brune"), (3, "Cyan"));
        desktop.Front = 1;
        switcher.StartRound();
        switcher.NoteInjected(isDown: true);
        switcher.Press(100, 100);
        switcher.Release(160, 100);
        desktop.IsPointerInGame = false;
        switcher.Press(100, 100);
        switcher.Release(100, 100);
        desktop.IsPointerInGame = true;
        Click();
        switcher.Press(100, 100);
        switcher.Release(100, 100);
        desktop.Front = 99;
        switcher.FinishClick();
        switcher.StopRound();
        Click();

        Assert.Equal(
        [
            "Début : 3 fenêtre(s), fenêtre 1 devant",
            "Bouton enfoncé : ignoré, clic fait par un logiciel",
            "Bouton enfoncé : fenêtre 1",
            "Bouton relâché : ignoré, glissement",
            "Bouton enfoncé : ignoré, pas sur une fenêtre du jeu",
            "Bouton relâché : ignoré",
            "Bouton enfoncé : fenêtre 1",
            "Bouton relâché : clic",
            "Passage à la fenêtre 2",
            "Résultat : fenêtre 2 devant, fenêtre 2 sous le clic",
            "Bouton enfoncé : fenêtre 2",
            "Bouton relâché : clic",
            "Pas de changement : clic sur la fenêtre 2, mais autre programme devant",
            "Résultat : autre programme devant, aucune fenêtre du jeu sous le clic",
            "Fin",
        ], LoggedNotes());

        switcher.StartRound();
        Assert.Single(LoggedNotes());
    }

    [Fact]
    public void The_log_stops_growing_at_its_limit()
    {
        var log = new ClickModeLog(data.Directory.ClickModeLogFile, TimeProvider.System);
        log.Start("Début");
        for (var line = 0; line < 5000; line++) log.Note("Bouton enfoncé : fenêtre 1");
        Assert.InRange(new FileInfo(data.Directory.ClickModeLogFile).Length, ClickModeLog.LongestLength - 100, ClickModeLog.LongestLength);
    }

    [Fact]
    public void A_log_that_cannot_be_written_does_not_stop_the_mode()
    {
        Open((1, "Alba"), (2, "Brune"));
        desktop.Front = 1;
        Directory.CreateDirectory(data.Directory.ClickModeLogFile);
        Assert.True(switcher.StartRound());
        Assert.Equal((SwitchResult.Switched, 2), Click());
    }

    [Fact]
    public void A_round_needs_two_windows()
    {
        Open((1, "Alba"));
        Assert.False(switcher.StartRound());
        Assert.False(switcher.IsRoundOn);
    }

    [Fact]
    public void Direct_shortcuts_are_only_held_while_the_game_is_in_front()
    {
        Assert.Empty(AccountShortcuts.Wanted(isOn: false, isGameInFront: true));
        Assert.Empty(AccountShortcuts.Wanted(isOn: true, isGameInFront: false).Intersect(AccountShortcuts.Direct));
        Assert.Equal(4, AccountShortcuts.Wanted(isOn: true, isGameInFront: true).Intersect(AccountShortcuts.Direct).Count());
    }

    private AccountSwitcher Restarted() => new(desktop, new(new SettingsStore(database)), new(data.Directory.ClickModeLogFile, new ManualClock(new(2026, 12, 27, 20, 0, 0, TimeSpan.Zero))));

    private void Open(params (nint Window, string Title)[] windows)
    {
        desktop.Windows = [.. windows.Select(window => new GameWindow(window.Window, window.Title))];
        if (desktop.Windows.All(window => window.Handle != desktop.Front)) desktop.Front = windows[0].Window;
        switcher.Refresh();
    }

    private string[] LoggedNotes() => [.. File.ReadAllLines(data.Directory.ClickModeLogFile).Select(line => line["20:00:00.000  ".Length..])];

    private IEnumerable<string?> Names() => switcher.Accounts.Select(account => account.Character);

    private (SwitchResult, nint) Click()
    {
        switcher.Press(100, 100);
        switcher.Release(102, 99);
        return (switcher.FinishClick(), desktop.Front);
    }

    private (SwitchResult, nint) ClickAndActivate()
    {
        switcher.Press(100, 100);
        desktop.Front = desktop.OnTop;
        switcher.Release(100, 100);
        return (switcher.FinishClick(), desktop.Front);
    }

    private sealed class Desktop : IGameWindows
    {
        public IReadOnlyList<GameWindow> Windows { get; set; } = [];
        public nint Front { get; set; }
        public bool IsPointerInGame { get; set; } = true;
        public bool Refuses { get; set; }

        public IReadOnlyList<GameWindow> Open() => Windows;

        public bool OnlyRaises { get; set; }
        public nint OnTop { get; set; }

        public nint GameAreaAt(int x, int y) => !IsPointerInGame ? 0 : OnTop != 0 ? OnTop : Front;

        public bool WaitForFront(nint window) => Front == window;

        public bool Show(nint window, IReadOnlyList<nint> games, int x, int y)
        {
            if (!OnlyRaises) return BringForward(window);
            OnTop = window;
            return true;
        }

        public bool BringForward(nint window)
        {
            if (Refuses) return false;
            if (OnTop != 0 && Front != window) OnTop = window;
            Front = window;
            return true;
        }
    }
}
