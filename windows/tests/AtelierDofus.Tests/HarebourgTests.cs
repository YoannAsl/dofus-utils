using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Harebourg;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class HarebourgTests
{
    private static readonly PixelRect Captured = new(0, 0, 2000, 1070);

    [Theory]
    [InlineData(LifeRange.From100To90, 0, 11, 8)]
    [InlineData(LifeRange.From89To75, 0, 11, 14)]
    [InlineData(LifeRange.From74To45, 0, 8, 11)]
    [InlineData(LifeRange.From44To30, 0, 11, 14)]
    [InlineData(LifeRange.From29To0, 0, 11, 8)]
    [InlineData(LifeRange.From100To90, 1, 8, 11)]
    [InlineData(LifeRange.From89To75, 1, 14, 11)]
    [InlineData(LifeRange.From74To45, 1, 11, 14)]
    [InlineData(LifeRange.From44To30, 2, 11, 8)]
    [InlineData(LifeRange.From29To0, 3, 14, 11)]
    [InlineData(LifeRange.From29To0, 4, 11, 8)]
    public void Life_and_melee_hits_decide_where_to_aim(LifeRange life, int hits, int column, int row)
    {
        var fight = Fight(new(11, 11), life, hits);
        Assert.Equal(new RoomCell(column, row), fight.GuideFor(new(14, 11))!.Value.Aim);
    }

    [Fact]
    public void The_enemy_up_right_at_44_to_30_percent_is_hit_by_aiming_down_right()
    {
        var view = new RoomView(Captured);
        var fight = Fight(new(8, 8), LifeRange.From44To30);
        var (player, enemy, aim) = (view.CenterOf(new(8, 8)), view.CenterOf(new(8, 4)), view.CenterOf(fight.GuideFor(new(8, 4))!.Value.Aim));
        Assert.True(enemy.X > player.X && enemy.Y < player.Y);
        Assert.Equal((enemy.X, 2 * player.Y - enemy.Y), aim);
    }

    [Fact]
    public void Aiming_where_it_says_lands_on_the_wanted_cell()
    {
        foreach (var life in Enum.GetValues<LifeRange>())
        {
            for (var hits = 0; hits < 5; hits++)
            {
                var fight = Fight(new(8, 10), life, hits);
                foreach (var cell in HarebourgRoom.Cells)
                {
                    if (fight.GuideFor(cell) is not { } guide || fight.GuideFor(guide.Aim) is not { } aimed) continue;
                    Assert.Equal(cell, aimed.Landing);
                }
            }
        }
    }

    [Fact]
    public void Half_a_turn_gives_one_cell_to_aim_at_and_to_land_on()
    {
        Assert.True(Fight(new(11, 11), LifeRange.From74To45).GuideFor(new(13, 12))!.Value.IsOneCell);
        Assert.False(Fight(new(11, 11), LifeRange.From89To75).GuideFor(new(13, 12))!.Value.IsOneCell);
    }

    [Fact]
    public void Choosing_the_life_again_forgets_the_hits_of_the_last_turn()
    {
        var fight = Fight(new(11, 11), LifeRange.From89To75, 2);
        fight.StartTurn(LifeRange.From89To75);
        Assert.Equal(0, fight.MeleeHits);
    }

    [Fact]
    public void Nothing_is_shown_without_a_player_nor_on_a_cell_that_cannot_be_targeted()
    {
        Assert.Null(new HarebourgFight().GuideFor(new(5, 5)));
        var fight = Fight(new(11, 11), LifeRange.From100To90);
        Assert.All([new(11, 11), new(9, 9), new(12, 6), new(0, 0)], (RoomCell cell) => Assert.Null(fight.GuideFor(cell)));
    }

    [Fact]
    public void The_player_can_only_stand_on_the_floor()
    {
        var fight = Fight(new(11, 11), LifeRange.From100To90);
        Assert.False(fight.MarkPlayer(new(10, 10)));
        Assert.Equal(new RoomCell(11, 11), fight.Player);
    }

    [Theory]
    [InlineData(885, 270, 3, 5)]
    [InlineData(1068, 270, 5, 3)]
    [InlineData(471, 477, 3, 14)]
    [InlineData(471, 569, 5, 16)]
    [InlineData(885, 546, 9, 11)]
    [InlineData(1023, 570, 11, 10)]
    [InlineData(977, 593, 11, 11)]
    public void The_fighters_of_the_capture_stand_on_their_cells(int x, int y, int column, int row) =>
        Assert.Equal(new RoomCell(column, row), new RoomView(Captured).CellAt(x, y));

    [Theory]
    [InlineData(608, 295, Ground.Wall)]
    [InlineData(703, 317, Ground.Hole)]
    [InlineData(1299, 456, Ground.Wall)]
    [InlineData(1210, 480, Ground.Hole)]
    [InlineData(1360, 408, Ground.Hole)]
    [InlineData(978, 525, Ground.Wall)]
    [InlineData(655, 610, Ground.Hole)]
    [InlineData(885, 778, Ground.Wall)]
    [InlineData(945, 755, Ground.Hole)]
    [InlineData(1530, 640, Ground.Wall)]
    [InlineData(340, 477, Ground.Floor)]
    [InlineData(300, 524, Ground.Outside)]
    [InlineData(1615, 570, Ground.Floor)]
    [InlineData(1650, 524, Ground.Outside)]
    [InlineData(978, 215, Ground.Floor)]
    [InlineData(930, 200, Ground.Outside)]
    [InlineData(978, 840, Ground.Floor)]
    [InlineData(1025, 850, Ground.Outside)]
    public void Walls_holes_and_edges_are_where_the_capture_shows_them(int x, int y, Ground ground) =>
        Assert.Equal(ground, HarebourgRoom.GroundAt(new RoomView(Captured).CellAt(x, y)));

    [Theory]
    [InlineData(0, 0, 2000, 1070)]
    [InlineData(0, 32, 2560, 1369)]
    [InlineData(-1920, 40, 1920, 1000)]
    [InlineData(300, 200, 1280, 720)]
    [InlineData(0, 0, 3440, 1400)]
    public void Every_cell_is_found_under_its_centre_and_near_its_corners(int x, int y, int width, int height)
    {
        var view = new RoomView(new(x, y, width, height));
        foreach (var cell in HarebourgRoom.Cells)
        {
            var center = view.CenterOf(cell);
            Assert.True(view.Bounds.Contains(center.X, center.Y));
            foreach (var (across, down) in new (double, double)[] { (0, 0), (0.95, 0), (-0.95, 0), (0, 0.95), (0, -0.95) })
            {
                Assert.Equal(cell, view.CellAt(center.X + across * view.HalfWidth, center.Y + down * view.HalfHeight));
            }
        }
    }

    [Fact]
    public void Each_game_window_keeps_its_own_fight_until_it_closes()
    {
        var fights = new HarebourgFights();
        fights.In(1).StartTurn(LifeRange.From74To45);
        fights.In(2).AddMeleeHit();
        Assert.Equal((LifeRange.From74To45, 0), (fights.In(1).Life, fights.In(1).MeleeHits));
        Assert.Equal((LifeRange.From100To90, 1), (fights.In(2).Life, fights.In(2).MeleeHits));

        fights.ForgetClosed(window => window == 2);
        Assert.Equal((LifeRange.From100To90, 1), (fights.In(1).Life, fights.In(2).MeleeHits));
    }

    [Fact]
    public void The_panel_says_why_a_spell_cannot_go_there()
    {
        var fight = Fight(new(11, 11), LifeRange.From100To90);
        var panel = new HarebourgPanelViewModel();
        panel.Follow(fight);
        panel.Explain("Ctrl+Alt+P", isShortcutTaken: false, findsPlayer: true, wasRefused: false, fight.GuideFor(new(3, 14)));
        Assert.Equal("Toucher ici : impossible, il faudrait viser hors de la salle.", panel.Message);
        panel.Explain("Ctrl+Alt+P", isShortcutTaken: false, findsPlayer: true, wasRefused: false, new(new(10, 10), new(12, 6)));
        Assert.Equal("Viser ici : échec critique, le sort part dans un mur.\nToucher ici : impossible, il faudrait viser dans un trou.", panel.Message);
    }

    private static HarebourgFight Fight(RoomCell player, LifeRange life, int hits = 0)
    {
        var fight = new HarebourgFight();
        Assert.True(fight.MarkPlayer(player));
        fight.StartTurn(life);
        for (var hit = 0; hit < hits; hit++) fight.AddMeleeHit();
        return fight;
    }
}

[Collection(nameof(GlobalHotkey))]
public sealed class HarebourgPageTests : IDisposable
{
    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly List<string> asked = [];
    private bool isTaken;

    public HarebourgPageTests()
    {
        database = data.Open();
        GlobalHotkey.Register = (_, shortcut) =>
        {
            asked.Add(shortcut.Label);
            return !isTaken;
        };
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void The_shortcut_is_asked_for_only_once_the_help_is_on_and_the_choice_is_kept()
    {
        OnPage(page =>
        {
            Assert.False(page.IsOn);
            Assert.Empty(asked);
            page.IsOn = true;
            Assert.Equal(["Ctrl+Alt+P"], asked);
            Assert.Null(page.ShortcutProblem);
        });
        OnPage(page => Assert.True(page.IsOn));
    }

    [Fact]
    public void A_taken_shortcut_is_said_until_the_help_is_turned_off() => OnPage(page =>
    {
        isTaken = true;
        page.IsOn = true;
        Assert.StartsWith("Ctrl+Alt+P est déjà pris", page.ShortcutProblem);
        page.IsOn = false;
        Assert.Null(page.ShortcutProblem);
    });

    private void OnPage(Action<HarebourgViewModel> check) => WindowsThread.Run(() =>
    {
        using var page = new HarebourgViewModel(new(database));
        check(page);
    });
}
