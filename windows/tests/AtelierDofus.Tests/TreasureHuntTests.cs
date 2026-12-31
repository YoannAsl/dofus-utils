using System.IO;
using System.Windows.Media.Imaging;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.TreasureHunts;

namespace AtelierDofus.Tests;

public sealed class TreasureHuntTests : IDisposable
{
    private const int X = 1100, Y = 300;

    private readonly TemporaryData data = new();
    private readonly ManualClock clock = new(DateTimeOffset.UnixEpoch);
    private readonly UpscalingTextReader reader = new(new WindowsTextRecognizer());
    private readonly FakeHuntDb dofusDb = new();
    private readonly List<string> clipboard = [];
    private readonly List<HuntNotice> notices = [];
    private readonly List<WatchEvent> events = [];
    private readonly Queue<TaskCompletionSource> pauses = [];
    private bool isClipboardBusy;
    private bool isGameInFront = true;
    private AuctionWatcher watcher;
    private TreasureHuntViewModel page;

    public TreasureHuntTests() => Start();

    public void Dispose()
    {
        page.Dispose();
        data.Dispose();
    }

    [Theory]
    [InlineData(2000, 1088, 1, 1426, 130)]
    [InlineData(2560, 1392, 1.28, 60, 340)]
    [InlineData(2560, 1392, 1.28, 2230, 1000)]
    [InlineData(1920, 1044, 0.96, 700, 500)]
    [InlineData(3840, 2088, 1.92, 1500, 900)]
    public async Task Copies_the_command_wherever_the_panel_is(int width, int height, double scale, int x, int y)
    {
        await WatchAsync(HuntScreen.Game(width, height), 3);
        await WatchAsync(HuntScreen.Game(width, height, HuntScreen.Fixture("first_clue_left"), x, y, scale), 12);

        Assert.Equal(["/travel 15 -61"], clipboard);
        Assert.Equal(("Cactus sans épines", "/travel 15 -61", "Copiée"), (page.Heading, page.TravelCommand, page.CopyStatus));
        Assert.StartsWith("4 cartes vers la gauche · [15,-61]", page.Details);
        Assert.Equal("Étape 1/5 · départ [19,-61] · 4 essais restants", page.StepText);
        Assert.Contains("Commande copiée", Assert.Single(notices).Details);
    }

    [Fact]
    public async Task Follows_the_real_first_step_to_the_start_of_the_second()
    {
        await ShowAsync(HuntScreen.FirstStep(0));
        await ShowAsync(HuntScreen.FirstStep(1));
        Assert.Equal(("Phorreur méfiant", null), (page.Heading, page.TravelCommand));
        Assert.StartsWith("Avance vers la droite depuis [15,-61], carte par carte.", page.Details);

        await ShowAsync(HuntScreen.FirstStep(2), new(17, -61));
        await ShowAsync(HuntScreen.FirstStep(3));
        await ShowAsync(HuntScreen.FirstStep(4));
        await ShowAsync(HuntScreen.FirstStep(5));
        Assert.Equal(("Tous les indices sont trouvés", null), (page.Heading, page.TravelCommand));
        Assert.Equal(["[15,-61]", "[17,-61] · ta position", "[20,-61]", "[16,-61]", "[16,-64]"], page.Lines.Select(line => line.PositionText));

        await ShowAsync(HuntScreen.Fixture("second_step_down"));
        Assert.Equal(["/travel 15 -61", "/travel 20 -61", "/travel 16 -61", "/travel 16 -64", "/travel 16 -62"], clipboard);
        Assert.StartsWith("Étape 2/5 · départ [16,-64]", page.StepText);
        Assert.Equal(6, dofusDb.Requests.Count);
    }

    [Fact]
    public async Task Says_once_that_nothing_is_left_to_copy()
    {
        await ShowAsync(HuntScreen.Fixture("single_clue_found_up"));
        Assert.Equal(["Tous les indices sont trouvés"], notices.Select(notice => notice.Heading));
        Assert.Equal("[15,-60]", Assert.Single(page.Lines).PositionText);

        await ShowAsync(HuntScreen.Fixture("fight"));
        await WatchAsync(Frame(HuntScreen.Fixture("fight")), 20);
        Assert.Equal(["Tous les indices sont trouvés", "Dernière étape"], notices.Select(notice => notice.Heading));
        Assert.Equal("Étape 5/5 · départ [15,-60]", page.StepText);
        Assert.Empty(clipboard);
    }

    [Theory]
    [InlineData(Rotation.Rotate0, HuntDirection.Left)]
    [InlineData(Rotation.Rotate90, HuntDirection.Up)]
    [InlineData(Rotation.Rotate180, HuntDirection.Right)]
    [InlineData(Rotation.Rotate270, HuntDirection.Down)]
    public async Task Reads_the_four_arrows(Rotation rotation, HuntDirection direction)
    {
        foreach (var scale in new[] { 0.96, 1, 1.28, 1.92 })
        {
            var frame = HuntScreen.Game(1400, 1000, HuntScreen.Turned(HuntScreen.Fixture("first_clue_left"), rotation), 300, 200, scale);
            var reading = await HuntPanelReader.ReadAsync(reader, frame, new(250, 180, 700, 800), scale);
            Assert.Equal(direction, Assert.Single(reading!.Panel!.Lines).Direction);
        }
    }

    [Fact]
    public async Task An_unknown_icon_is_not_taken_for_an_arrow()
    {
        await ShowAsync(HuntScreen.WithoutArrow(HuntScreen.Fixture("first_clue_left"), 0));
        Assert.Empty(clipboard);
        Assert.Contains("flèche", page.Details);
    }

    [Fact]
    public async Task The_closing_bracket_is_not_a_digit()
    {
        foreach (var scale in new[] { 1, 1.28, 1.92 })
        {
            var region = new PixelRect(180, 90, (int)(300 * scale), (int)(300 * scale));
            var full = await HuntPanelReader.ReadAsync(reader, HuntScreen.Game(1000, 900, HuntScreen.Fixture("first_clue_left"), 200, 100, scale), region, scale);
            var shorter = await HuntPanelReader.ReadAsync(reader, HuntScreen.Game(1000, 900, HuntScreen.WithShortY(HuntScreen.Fixture("first_clue_left")), 200, 100, scale), region, scale);
            Assert.True(full?.Panel?.Start == new MapPosition(19, -61), $"{scale} {full}");
            Assert.True(shorter?.Panel is not { } read || read.Start == new MapPosition(19, -6), $"{scale} {shorter}");
        }
        Assert.Equal(new(19, -61), WrittenPosition.Read("[19,-611", HuntScreen.Fixture("first_clue_left"), new(70, 47, 51, 19)));
        Assert.Equal(new(19, -6), WrittenPosition.Read("[19,-61", HuntScreen.WithShortY(HuntScreen.Fixture("first_clue_left")), new(70, 47, 51, 19)));
        Assert.Null(WrittenPosition.Read("[19,-61", HuntScreen.Fixture("first_clue_left"), new(70, 47, 51, 19)));
        Assert.Null(WrittenPosition.Read("[19,-61", HuntScreen.Fixture("first_clue_left"), new(70, 47, 43, 19)));
    }

    [Theory]
    [InlineData(0xFF5BC236u)]
    [InlineData(0xFFE0402Eu)]
    [InlineData(0xFF3E8EE8u)]
    [InlineData(0xFFF07818u)]
    public async Task Another_marker_colour_is_an_unknown_state(uint colour)
    {
        await ShowAsync(HuntScreen.Recoloured(HuntScreen.FirstStep(1), 0, colour));

        Assert.Empty(clipboard);
        Assert.Equal("Repère non reconnu", page.Heading);
        var picture = ImageConversion.FromFile(Assert.Single(Directory.GetFiles(data.Directory.UnknownHuntsFolder)));
        Assert.InRange(picture.Width, 200, 235);
        Assert.InRange(picture.Height, 200, 245);
    }

    [Fact]
    public async Task Follows_validated_clues_to_a_target_on_a_path_that_leaves_the_line()
    {
        dofusDb.Maps[(15, -63)] = ["Anneau d'or"];
        dofusDb.Maps[(12, -63)] = ["Clef dorée"];
        dofusDb.Maps[(12, -65)] = ["Menottes"];
        dofusDb.Maps[(13, -65)] = ["Gravure de logo Ankama"];
        await ShowAsync(HuntScreen.Fixture("five_validated"));

        Assert.Equal(["/travel 13 -58"], clipboard);
        Assert.Equal(("Cairn", false), (page.Heading, page.IsCorrecting));
        Assert.StartsWith("7 cartes vers le bas · [13,-58]", page.Details);
        Assert.Equal(["[15,-61]", "[15,-63]", "[12,-63]", "[12,-65]", "[13,-65]", "[13,-58]"], page.Lines.Select(line => line.PositionText));
        Assert.Empty(Directory.Exists(data.Directory.UnknownHuntsFolder) ? Directory.GetFiles(data.Directory.UnknownHuntsFolder) : []);
    }

    [Fact]
    public async Task Follows_validated_clues_before_hidden_ones()
    {
        dofusDb.Maps[(-33, -58)] = ["Anneau d'or"];
        dofusDb.Maps[(-30, -58)] = ["Crâne de likrone"];
        dofusDb.Maps[(-30, -61)] = ["Gravure de clef"];
        await ShowAsync(HuntScreen.Fixture("two_validated"));
        Assert.Equal(["/travel -30 -61"], clipboard);
        Assert.False(page.IsCorrecting);
    }

    [Fact]
    public async Task A_tooltip_over_the_panel_copies_nothing()
    {
        dofusDb.Maps[(-31, -56)] = ["Cadran solaire"];
        dofusDb.Maps[(-31, -58)] = ["Anneau d'or"];
        dofusDb.Maps[(-34, -58)] = ["Bouton de couture"];
        await ShowAsync(HuntScreen.Fixture("tooltip_over_validated"));
        Assert.Contains(events, seen => seen is WatchEvent.HuntRead);
        Assert.Empty(clipboard);
        Assert.Null(page.TravelCommand);
    }

    [Fact]
    public async Task A_marker_too_dark_to_tell_is_refused()
    {
        await ShowAsync(HuntScreen.Recoloured(HuntScreen.Fixture("first_clue_left"), 0, 0xFF6A6C78));
        Assert.Empty(clipboard);
        Assert.Equal("Panneau de chasse mal lu", page.Heading);
    }

    [Fact]
    public async Task Markers_that_disagree_with_the_revealed_clues_are_refused()
    {
        await ShowAsync(HuntScreen.Recoloured(HuntScreen.FirstStep(3), 1, 0xFFFFFFFF));
        await ShowAsync(HuntScreen.Recoloured(HuntScreen.Fixture("first_clue_left"), 0, 0xFFF6C443));
        Assert.Empty(clipboard);
        Assert.Equal("Panneau de chasse mal lu", page.Heading);
    }

    [Fact]
    public async Task Starts_in_the_middle_of_a_step()
    {
        await ShowAsync(HuntScreen.FirstStep(4), new(19, -61));
        Assert.Empty(clipboard);
        Assert.Equal(("Où était « Phorreur méfiant » ?", true, null), (page.Heading, page.IsCorrecting, page.CorrectionLabel));
        Assert.Equal("Position à indiquer", notices[^1].Heading);

        page.CorrectionText = "ailleurs";
        page.UsePositionCommand.Execute(null);
        Assert.NotNull(page.CorrectionProblem);
        page.CorrectionText = "17, -61";
        page.UsePositionCommand.Execute(null);
        await page.Work;
        Assert.Equal(["/travel 16 -64"], clipboard);
        Assert.False(page.IsCorrecting);
        Assert.Equal("[17,-61] · indiquée", page.Lines[1].PositionText);
    }

    [Theory]
    [InlineData(17, -61, true)]
    [InlineData(17, -60, false)]
    [InlineData(14, -61, false)]
    public async Task Assumes_the_players_position_after_a_creature_only_on_the_way(int x, int y, bool isPossible)
    {
        await ShowAsync(HuntScreen.FirstStep(2), new(x, y));
        Assert.Equal(isPossible ? ["/travel 20 -61"] : [], clipboard);
        if (isPossible) Assert.Contains("Départ supposé : ta position [17,-61]", notices[^1].Details);
        else Assert.Equal("Position à indiquer", notices[^1].Heading);
    }

    [Fact]
    public async Task A_creature_found_past_a_bridge_starts_the_next_clue_from_the_player()
    {
        await HandleAsync(BridgePanel(found: 0), new(28, -28));
        await HandleAsync(BridgePanel(found: 1), new(23, -28));
        await HandleAsync(BridgePanel(found: 2), new(16, -26));

        Assert.Equal("/travel 16 -30", clipboard[^1]);
        Assert.Equal(["[23,-28]", "[16,-26] · ta position, décalée", "[16,-30]"], page.Lines.Select(line => line.PositionText));
        Assert.Contains("Départ décalé : ta position [16,-26]", page.Details);
        Assert.Contains("Départ décalé : ta position [16,-26]", notices[^1].Details);
        Assert.False(page.IsCorrecting);

        page.CorrectCommand.Execute(page.Lines[1]);
        page.CorrectionText = "17,-25";
        page.UsePositionCommand.Execute(null);
        Assert.False(page.IsCorrecting);
        await SettleAsync();
        Assert.Equal("/travel 17 -29", clipboard[^1]);
        Assert.DoesNotContain("décalé", page.Details);
    }

    [Theory]
    [InlineData(HuntDirection.Left, -7, 2, true)]
    [InlineData(HuntDirection.Left, -2, -2, true)]
    [InlineData(HuntDirection.Left, -2, 3, false)]
    [InlineData(HuntDirection.Left, 7, 2, false)]
    [InlineData(HuntDirection.Left, 0, 0, false)]
    [InlineData(HuntDirection.Right, 7, -2, true)]
    [InlineData(HuntDirection.Right, -7, 2, false)]
    [InlineData(HuntDirection.Up, 2, -7, true)]
    [InlineData(HuntDirection.Up, 7, -2, false)]
    [InlineData(HuntDirection.Down, -2, 7, true)]
    [InlineData(HuntDirection.Down, 2, -7, false)]
    public async Task Uses_the_player_off_the_line_only_when_mostly_forward(HuntDirection direction, int x, int y, bool isUsed)
    {
        var player = new MapPosition(x, y);
        var creature = Line("Phorreur méfiant", direction, HuntMarker.White);
        var tracker = new HuntTracker(NextStart());
        tracker.Observe(new(1, 5, new(0, 0), [creature], 4), new(0, 0));
        tracker.Observe(new(1, 5, new(0, 0), [creature with { Marker = HuntMarker.Yellow }, creature], 4), player);

        var advice = (await tracker.AdviseAsync())!.Advice;
        if (isUsed) Assert.Equal((player, player), advice is HuntAdvice.LookAround next ? (next.From, next.AsideStart) : default);
        else Assert.Equal(new HuntAdvice.PositionNeeded(0, "Phorreur méfiant", null, player), advice);
    }

    [Fact]
    public async Task A_position_off_the_line_is_only_offered_after_a_late_start()
    {
        await HandleAsync(BridgePanel(found: 2), new(16, -26));
        Assert.Empty(clipboard);
        Assert.Equal("Où était « Phorreur méfiant » ?", page.Heading);
        Assert.Equal(["[16,-26]"], page.SuggestedPositions);

        page.CorrectCommand.Execute(page.Lines[1]);
        Assert.Equal(["[16,-26]"], page.SuggestedPositions);
        page.UseSuggestionCommand.Execute("[16,-26]");
        await SettleAsync();
        Assert.Equal(["/travel 16 -30"], clipboard);
    }

    [Fact]
    public async Task Never_offers_the_position_of_an_earlier_clue()
    {
        await HandleAsync(BridgePanel(found: 1), new(23, -28));
        await HandleAsync(BridgePanel(found: 2), null);
        Assert.Equal("Où était « Phorreur méfiant » ?", page.Heading);
        Assert.Empty(page.SuggestedPositions);
        Assert.DoesNotContain("[23,-28]", page.Details);
    }

    [Fact]
    public async Task After_a_late_start_only_the_last_found_creature_gets_the_players_position()
    {
        var creature = Line("Phorreur méfiant", HuntDirection.Left, HuntMarker.Yellow);
        await HandleAsync(new(3, 5, new(28, -28), [creature, creature, Line("Fer à cheval", HuntDirection.Up, HuntMarker.White)], 4), new(16, -26));
        Assert.Empty(page.SuggestedPositions);
        page.CorrectCommand.Execute(page.Lines[0]);
        Assert.Empty(page.SuggestedPositions);

        page.CorrectionText = "23,-28";
        page.UsePositionCommand.Execute(null);
        await SettleAsync();
        Assert.Equal(["[16,-26]"], page.SuggestedPositions);
    }

    [Fact]
    public async Task The_warning_about_an_off_line_start_stays_until_a_correction()
    {
        dofusDb.Maps[(14, -30)] = ["Pioche plantée"];
        var panel = BridgePanel(found: 2);
        await HandleAsync(BridgePanel(found: 1), new(23, -28));
        await HandleAsync(panel, new(16, -26));
        await HandleAsync(panel with { Lines = [.. panel.Lines.Take(2), panel.Lines[2] with { Marker = HuntMarker.Yellow }, Line("Pioche plantée", HuntDirection.Left, HuntMarker.White)] }, new(16, -30));
        Assert.Equal("/travel 14 -30", clipboard[^1]);
        Assert.Contains("Départ décalé : ta position [16,-26]", page.Details);
        Assert.Contains("Départ décalé : ta position [16,-26]", notices[^1].Details);

        page.CorrectCommand.Execute(page.Lines[2]);
        page.UsePositionCommand.Execute(null);
        await SettleAsync();
        Assert.DoesNotContain("décalé", page.Details);
    }

    [Fact]
    public async Task A_clue_known_by_DofusDB_ignores_a_player_off_the_line()
    {
        await HandleAsync(BridgePanel(found: 0), new(28, -28));
        await HandleAsync(BridgePanel(found: 1), new(22, -26));
        Assert.Equal("Phorreur méfiant", page.Heading);
        Assert.Equal("[23,-28]", page.Lines[0].PositionText);
        Assert.Contains("depuis [23,-28]", page.Details);
    }

    [Fact]
    public async Task An_unknown_marker_offers_the_position_of_the_player()
    {
        var panel = BridgePanel(found: 1);
        await HandleAsync(panel, new(23, -28));
        await HandleAsync(panel with { Lines = [panel.Lines[0], panel.Lines[1] with { Marker = HuntMarker.OtherColour }] }, new(16, -26));
        Assert.Equal("Repère non reconnu", page.Heading);
        Assert.Equal(["[16,-26]"], page.SuggestedPositions);
    }

    [Fact]
    public async Task Asks_when_the_player_marked_another_map_than_expected()
    {
        await ShowAsync(HuntScreen.FirstStep(2), new(17, -61));
        await ShowAsync(HuntScreen.FirstStep(3), new(19, -61));
        Assert.Equal("Position à confirmer", notices[^1].Heading);
        Assert.Equal(["[19,-61]", "[20,-61]"], page.SuggestedPositions);

        page.UseSuggestionCommand.Execute("[19,-61]");
        await page.Work;
        Assert.Equal(["/travel 20 -61", "/travel 16 -61"], clipboard);
    }

    [Fact]
    public async Task A_clue_missing_from_DofusDB_is_described_and_not_copied()
    {
        dofusDb.Maps.Remove((15, -61));
        dofusDb.Maps.Remove((12, -61));
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        Assert.Empty(clipboard);
        Assert.Equal("Absent de DofusDB dans cette direction. À chercher vers la gauche depuis [19,-61].", page.Details);

        await ShowAsync(HuntScreen.Fixture("second_step_down"));
        Assert.Equal(["/travel 16 -62"], clipboard);
    }

    [Fact]
    public async Task Asks_DofusDB_again_after_a_failure()
    {
        dofusDb.IsOffline = true;
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        Assert.Equal("DofusDB ne répond pas", page.Heading);
        var tried = dofusDb.Requests.Count;
        await WatchAsync(Frame(HuntScreen.Fixture("first_clue_left")), 5);
        Assert.Equal(tried, dofusDb.Requests.Count);

        await ResumeAsync();
        Assert.Equal(["Cactus sans épines"], page.Lines.Select(line => line.Name));
        Assert.Single(notices);
        dofusDb.IsOffline = false;
        await ResumeAsync();
        Assert.Equal(["/travel 15 -61"], clipboard);
    }

    [Fact]
    public async Task Leaves_the_clipboard_alone_while_nothing_changes()
    {
        var open = Frame(HuntScreen.Fixture("first_clue_left"));
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        clipboard.Clear();
        await WatchAsync(open, 30);
        await WatchAsync(HuntScreen.Game(1800, 1000), 12);
        Assert.Contains(events, seen => seen is WatchEvent.HuntClosed);
        Assert.Equal(("Aucune chasse à l’écran", null), (page.Heading, page.TravelCommand));

        await WatchAsync(open, 12);
        await WatchAsync(HuntScreen.Game(1800, 1000, HuntScreen.Fixture("first_clue_left"), 200, 500), 14);
        Assert.Empty(clipboard);
        Assert.Equal(("/travel 15 -61", "Déjà copiée"), (page.TravelCommand, page.CopyStatus));

        page.CopyAgainCommand.Execute(null);
        Assert.Equal(["/travel 15 -61"], clipboard);
    }

    [Fact]
    public async Task Waits_for_the_game_and_for_a_busy_clipboard()
    {
        isGameInFront = false;
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        Assert.Empty(clipboard);
        isGameInFront = isClipboardBusy = true;
        await ResumeAsync();
        isClipboardBusy = false;
        await ResumeAsync();
        Assert.Equal(["/travel 15 -61"], clipboard);

        isClipboardBusy = true;
        await ShowAsync(HuntScreen.Fixture("second_step_down"));
        await ResumeAsync();
        await ResumeAsync();
        await ResumeAsync();
        Assert.Contains("presse-papiers est occupé", notices[^1].Details);
        isClipboardBusy = false;
        notices[^1].Copy!();
        Assert.Equal("/travel 16 -62", clipboard[^1]);
    }

    [Fact]
    public async Task Switching_off_cancels_a_copy_that_was_waiting()
    {
        isGameInFront = false;
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        page.IsOn = false;
        isGameInFront = true;
        while (pauses.Count > 0) await ResumeAsync();
        Assert.Empty(clipboard);
        Assert.Empty(notices);
        Assert.Equal("Aucune chasse à l’écran", page.Heading);
    }

    [Fact]
    public async Task A_notice_waits_for_the_game()
    {
        isGameInFront = false;
        await ShowAsync(HuntScreen.FirstStep(1));
        Assert.Empty(notices);
        isGameInFront = true;
        while (pauses.Count > 0) await ResumeAsync();
        for (var wait = 0; wait < 100 && notices.Count == 0; wait++) await Task.Delay(10);
        Assert.Equal("Phorreur méfiant", Assert.Single(notices).Heading);
    }

    [Fact]
    public async Task A_position_against_the_arrow_must_be_confirmed()
    {
        await ShowAsync(HuntScreen.FirstStep(2));
        page.CorrectionText = "17,-50";
        page.UsePositionCommand.Execute(null);
        Assert.StartsWith("[17,-50] n’est pas à droite de [15,-61].", page.CorrectionProblem);
        page.UsePositionCommand.Execute(null);
        await SettleAsync();
        Assert.False(page.IsCorrecting);
        Assert.Equal("[17,-50] · indiquée", page.Lines[1].PositionText);
    }

    [Fact]
    public async Task A_correction_being_typed_survives_the_next_reading()
    {
        await ShowAsync(HuntScreen.FirstStep(1));
        page.CorrectCommand.Execute(page.Lines[0]);
        Assert.Equal("15,-61", page.CorrectionText);
        page.CorrectionText = "14,-";
        await ShowAsync(HuntScreen.FirstStep(2));
        Assert.Equal(("14,-", "Position de « Cactus sans épines »"), (page.CorrectionText, page.CorrectionLabel));
        await ShowAsync(HuntScreen.Fixture("second_step_down"));
        Assert.False(page.IsCorrecting);
    }

    [Fact]
    public async Task A_creature_needs_no_answer_from_DofusDB()
    {
        dofusDb.IsOffline = true;
        await ShowAsync(HuntScreen.FirstStep(1));
        Assert.Equal(("Phorreur méfiant", "Avance vers la droite, carte par carte. Clique sur son repère dès que tu le vois."), (page.Heading, page.Details));
    }

    [Fact]
    public async Task A_failed_attempt_stops_the_copies_until_a_correction()
    {
        var lines = new[] { Line("Cactus sans épines", HuntDirection.Left, HuntMarker.Yellow), Line("Fer à cheval", HuntDirection.Right, HuntMarker.White) };
        var tracker = new HuntTracker(dofusDb.Book(data.Directory.HuntCluesFile, clock));
        tracker.Observe(new(1, 5, new(19, -61), lines, 4), null);
        Assert.IsType<HuntAdvice.GoTo>((await tracker.AdviseAsync())!.Advice);

        tracker.Observe(new(1, 5, new(19, -61), lines, 3), null);
        Assert.Equal(new HuntAdvice.AttemptFailed(3), (await tracker.AdviseAsync())!.Advice);
        tracker.Correct(0, new(12, -61));
        Assert.Equal(new MapPosition(13, -61), Assert.IsType<HuntAdvice.GoTo>((await tracker.AdviseAsync())!.Advice).Target);

        tracker.Observe(new(1, 5, new(19, -61), lines, 4), null);
        Assert.Equal(new MapPosition(20, -61), Assert.IsType<HuntAdvice.GoTo>((await tracker.AdviseAsync())!.Advice).Target);
    }

    [Fact]
    public async Task Validating_keeps_the_positions_and_is_not_a_failed_attempt()
    {
        var panel = BridgePanel(found: 2);
        await HandleAsync(BridgePanel(found: 1), new(23, -28));
        await HandleAsync(panel, new(16, -26));
        await HandleAsync(panel with { AttemptsLeft = 3, Lines = [.. panel.Lines.Select(line => line.IsFound ? Validated(line) : line)] }, new(16, -27));

        Assert.Equal("Fer à cheval", page.Heading);
        Assert.Equal(["[23,-28]", "[16,-26] · ta position, décalée", "[16,-30]"], page.Lines.Select(line => line.PositionText));
        Assert.Equal((false, "/travel 16 -30"), (page.IsCorrecting, page.TravelCommand));
        Assert.Single(clipboard, "/travel 16 -30");
    }

    [Fact]
    public async Task A_validation_that_takes_a_clue_back_has_failed()
    {
        await HandleAsync(ThreeFound, new(16, -30));
        clipboard.Clear();
        await HandleAsync(ThreeFound with { AttemptsLeft = 3, Lines = [Validated(ThreeFound.Lines[0]), Validated(ThreeFound.Lines[1]), ThreeFound.Lines[2] with { Marker = HuntMarker.White }] }, new(16, -30));
        Assert.Equal("Essai raté", page.Heading);
        Assert.Empty(clipboard);
    }

    [Fact]
    public async Task A_tag_missed_after_a_validation_is_not_a_failed_attempt()
    {
        await HandleAsync(ThreeFound, new(16, -30));
        clipboard.Clear();
        var validated = ThreeFound with { AttemptsLeft = 3, Lines = [.. ThreeFound.Lines.Select(line => line.IsFound ? Validated(line) : line)] };
        await HandleAsync(validated with { Lines = [validated.Lines[0], validated.Lines[1] with { Status = null }, .. validated.Lines.Skip(2)] }, new(16, -30));
        Assert.Equal("Repère non reconnu", page.Heading);
        Assert.Empty(clipboard);

        await HandleAsync(validated, new(16, -30));
        Assert.Equal(("Pioche plantée", "/travel 14 -30"), (page.Heading, page.TravelCommand));
    }

    [Fact]
    public async Task An_attempt_that_leaves_a_clue_unconfirmed_has_failed()
    {
        var panel = BridgePanel(found: 2);
        var tracker = new HuntTracker(NextStart());
        tracker.Observe(BridgePanel(found: 1), new(23, -28));
        tracker.Observe(panel, new(16, -26));
        tracker.Observe(panel with { AttemptsLeft = 3, Lines = [Validated(panel.Lines[0]), .. panel.Lines.Skip(1)] }, null);
        Assert.Equal(new HuntAdvice.AttemptFailed(3), (await tracker.AdviseAsync())!.Advice);

        var validated = panel with { AttemptsLeft = 2, Lines = [Validated(panel.Lines[0]), Validated(panel.Lines[1]), panel.Lines[2]] };
        tracker.Observe(validated, null);
        Assert.IsType<HuntAdvice.GoTo>((await tracker.AdviseAsync())!.Advice);
        tracker.Observe(validated with { Lines = [validated.Lines[0], validated.Lines[1] with { Status = null }, validated.Lines[2]] }, null);
        tracker.Observe(validated with { AttemptsLeft = 1 }, null);
        Assert.Equal(new HuntAdvice.AttemptFailed(1), (await tracker.AdviseAsync())!.Advice);
    }

    [Theory]
    [InlineData(HuntMarker.Blue, HuntStatus.Validated, false)]
    [InlineData(HuntMarker.Blue, null, true)]
    [InlineData(HuntMarker.Blue, HuntStatus.UnderWay, true)]
    [InlineData(HuntMarker.Yellow, HuntStatus.Validated, true)]
    [InlineData(HuntMarker.OtherColour, HuntStatus.Validated, true)]
    [InlineData(HuntMarker.Yellow, HuntStatus.UnderWay, false)]
    public void Only_a_blue_marker_with_its_tag_is_validated(HuntMarker marker, HuntStatus? status, bool isUnusual) =>
        Assert.Equal(isUnusual, new HuntLine(["Cairn"], HuntDirection.Down, marker, status).IsUnusual);

    [Fact]
    public async Task The_nearest_map_follows_the_path_of_DofusDB_and_stays_on_disk()
    {
        Assert.Equal(new("Clef dorée", new(13, -59), 6, null), await FromLogoAsync("Clef dorée"));
        dofusDb.IsOffline = true;
        Assert.Equal(new("Coquillage à pois", new(12, -57), 8, null), await FromLogoAsync("Coquillage à pois"));
    }

    [Fact]
    public async Task A_map_that_is_not_ahead_is_never_the_target_and_does_not_lose_the_others()
    {
        dofusDb.Paths[(new(13, -65), HuntDirection.Down)] = [(13, -66, 1, ["Cairn"]), (13, -60, 5, ["Cairn", "Menottes"])];
        Assert.Equal(new MapPosition(13, -60), (await FromLogoAsync("Menottes")).Position);
        Assert.Null((await FromLogoAsync("Cairn")).Position);
    }

    [Fact]
    public async Task An_answer_for_another_direction_is_refused()
    {
        dofusDb.Paths[(new(13, -65), HuntDirection.Down)] = [(13, -66, 1, ["Cairn"]), (18, -64, 5, ["Cairn"])];
        await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => FromLogoAsync("Cairn"));
    }

    [Fact]
    public async Task Answers_kept_without_distances_are_still_read()
    {
        await NextStart().FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left);
        var kept = File.ReadAllText(data.Directory.HuntCluesFile);
        var older = System.Text.RegularExpressions.Regex.Replace(kept, "\"Distance\":\\d+,", "");
        Assert.NotEqual(kept, older);
        File.WriteAllText(data.Directory.HuntCluesFile, older);
        dofusDb.IsOffline = true;
        Assert.Equal(new("Cactus sans épines", new(15, -61), 4, null), await NextStart().FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left));
    }

    [Fact]
    public async Task A_marker_taken_back_forgets_what_followed()
    {
        var creature = Line("Phorreur méfiant", HuntDirection.Left, HuntMarker.White);
        var found = creature with { Marker = HuntMarker.Yellow };
        var next = Line("Cactus sans épines", HuntDirection.Left, HuntMarker.White);
        var tracker = new HuntTracker(dofusDb.Book(data.Directory.HuntCluesFile, clock));
        tracker.Observe(new(1, 5, new(19, -61), [creature], 4), null);
        tracker.Observe(new(1, 5, new(19, -61), [found, next], 4), new(17, -61));
        Assert.Equal(new MapPosition(17, -61), Assert.IsType<HuntAdvice.GoTo>((await tracker.AdviseAsync())!.Advice).From);

        tracker.Observe(new(1, 5, new(19, -61), [creature], 4), new(17, -61));
        Assert.IsType<HuntAdvice.LookAround>((await tracker.AdviseAsync())!.Advice);
        tracker.Observe(new(1, 5, new(19, -61), [found, next], 4), new(14, -61));
        Assert.Equal(new MapPosition(12, -61), Assert.IsType<HuntAdvice.GoTo>((await tracker.AdviseAsync())!.Advice).Target);
    }

    [Fact]
    public async Task Keeps_the_answers_of_DofusDB_for_the_next_start()
    {
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        Assert.Equal(2, dofusDb.Requests.Count);

        dofusDb.IsOffline = true;
        var again = await dofusDb.Book(data.Directory.HuntCluesFile, clock).FindNearestAsync(Line("Pioche plantée", HuntDirection.Left, HuntMarker.White), new(19, -61), HuntDirection.Left);
        Assert.Equal(new("Pioche plantée", new(16, -61), 3, null), again);
        Assert.Equal(2, dofusDb.Requests.Count);
    }

    [Theory]
    [InlineData("{\"Format\":1,\"Lines\":[{\"X\":19")]
    [InlineData("{\"Format\":1,\"Clues\":[null],\"Lines\":[null,{\"X\":19,\"Y\":-61,\"Direction\":4,\"AnsweredAt\":\"1970-01-01T00:00:00+00:00\",\"Maps\":[{\"X\":18,\"Y\":-60,\"Clues\":[850]}]}]}")]
    [InlineData("{\"Format\":99}")]
    public async Task A_damaged_file_of_answers_is_rebuilt(string content)
    {
        Directory.CreateDirectory(data.Directory.Path);
        File.WriteAllText(data.Directory.HuntCluesFile, content);
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        Assert.Equal(["/travel 15 -61"], clipboard);

        dofusDb.IsOffline = true;
        Assert.Equal(new MapPosition(15, -61), (await NextStart().FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left)).Position);
    }

    [Fact]
    public async Task An_old_answer_is_asked_again_and_named_when_DofusDB_is_silent()
    {
        await NextStart().FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left);
        clock.Advance(TimeSpan.FromDays(31));
        dofusDb.IsOffline = true;
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        Assert.Equal(["/travel 15 -61"], clipboard);
        Assert.Contains("DofusDB ne répond pas : sa réponse du 01/01/1970 est utilisée.", notices[^1].Details);

        dofusDb.IsOffline = false;
        dofusDb.Maps[(17, -61)] = ["Cactus sans épines"];
        Assert.Equal(new("Cactus sans épines", new(17, -61), 2, null), await NextStart().FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left));
    }

    [Fact]
    public async Task A_clue_missing_from_a_kept_answer_is_asked_once_more()
    {
        dofusDb.Maps.Remove((15, -61));
        dofusDb.Maps.Remove((12, -61));
        await NextStart().FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left);

        var book = NextStart();
        var asked = dofusDb.Requests.Count;
        Assert.Null((await book.FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left)).Position);
        Assert.Null((await book.FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left)).Position);
        Assert.Equal(asked + 1, dofusDb.Requests.Count);

        dofusDb.IsOffline = true;
        await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => NextStart().FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left));
        dofusDb.IsOffline = false;
        dofusDb.Maps[(15, -61)] = ["Cactus sans épines"];
        Assert.Equal(new MapPosition(15, -61), (await NextStart().FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left)).Position);
    }

    [Fact]
    public async Task Another_start_on_the_same_line_never_relies_on_an_unknown_gap()
    {
        await NextStart().FindNearestAsync(Cactus, new(14, -61), HuntDirection.Left);
        Assert.Equal(new MapPosition(15, -61), (await NextStart().FindNearestAsync(Cactus, new(19, -61), HuntDirection.Left)).Position);
        dofusDb.IsOffline = true;
        await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => NextStart().FindNearestAsync(Cactus, new(18, -61), HuntDirection.Left));
    }

    [Theory]
    [InlineData("player_in_town", -29, -57)]
    [InlineData("player_in_desert", 15, -60)]
    public async Task Reads_where_the_player_is(string fixture, int x, int y)
    {
        foreach (var scale in new[] { 0.96, 1, 1.28, 1.92 })
        {
            var frame = HuntScreen.Game((int)(2000 * scale), (int)(1088 * scale), scale: scale, player: fixture);
            Assert.Equal(new MapPosition(x, y), await PlayerPosition.ReadAsync(reader, frame.Crop(PlayerPosition.AreaIn(frame))));
        }
    }

    [Fact]
    public async Task A_position_of_the_player_that_is_not_clear_is_not_used()
    {
        foreach (var text in new[] { "29, 157 • Niveau 10", "Niveau 10", "-29 -57 • Niveau 10", "[10:21] 15, -60 • Niveau 70" })
        {
            var written = new WrittenText { Lines = [text] };
            Assert.Null(await PlayerPosition.ReadAsync(written, new(200, 60)));
        }
    }

    [Fact]
    public async Task Prices_are_still_read_beside_a_hunt()
    {
        var tree = new PaintedPopup("Bois de Frêne", "Niv. 1 • Bois", "35", ("1", "43"), ("10", "979"), ("100", "2 397"), ("1000", "26 190"));
        var hunt = Frame(HuntScreen.Fixture("first_clue_left"));
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        var popup = PopupPainter.Paint(1920, 1080, tree, 200, 300).Crop(new(200, 300, 380, 380));
        for (var row = 0; row < popup.Height; row++) popup.Row(row).CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(hunt.Bgra.AsSpan((300 + row) * hunt.Stride + 200 * PixelImage.BytesPerPixel)));
        await WatchAsync(hunt, 12);

        Assert.Equal(26190, Assert.Single(events.OfType<WatchEvent.PopupRead>()).Reading.Lots[^1].TotalPrice);
        Assert.Single(events.OfType<WatchEvent.HuntRead>());
    }

    [Theory]
    [InlineData(WatchTargets.TreasureHunts, 1)]
    [InlineData(WatchTargets.AuctionHouse, 0)]
    public async Task Each_kind_of_watching_can_be_switched_off(WatchTargets targets, int hunts)
    {
        watcher = new(reader, clock, targets);
        await ShowAsync(HuntScreen.Fixture("first_clue_left"));
        Assert.Equal(hunts, events.OfType<WatchEvent.HuntRead>().Count());
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(watcher), nameof(page))]
    private void Start()
    {
        watcher = new(reader, clock);
        page = new(new(dofusDb.Book(data.Directory.HuntCluesFile, clock)), new(data.Directory.UnknownHuntsFolder, new PngFiles(), clock), command =>
        {
            if (!isClipboardBusy) clipboard.Add(command);
            return !isClipboardBusy;
        }, () => isGameInFront, notices.Add, (_, cancellation) =>
        {
            var pause = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            cancellation.Register(() => pause.TrySetCanceled());
            lock (pauses) pauses.Enqueue(pause);
            return pause.Task;
        });
    }

    private HuntPanel ThreeFound
    {
        get
        {
            dofusDb.Maps[(20, -28)] = ["Gravure de clef"];
            dofusDb.Maps[(14, -30)] = ["Pioche plantée"];
            dofusDb.Maps[(20, -30)] = ["Fer à cheval"];
            dofusDb.Maps[(23, -28)] = ["Cactus sans épines"];
            HuntLine Found(string name, HuntDirection direction) => Line(name, direction, HuntMarker.Yellow);
            return new(3, 5, new(28, -28), [Found("Cactus sans épines", HuntDirection.Left), Found("Gravure de clef", HuntDirection.Left), Found("Fer à cheval", HuntDirection.Up), Line("Pioche plantée", HuntDirection.Left, HuntMarker.White)], 4);
        }
    }

    private HuntPanel BridgePanel(int found)
    {
        dofusDb.Maps[(23, -28)] = ["Cactus sans épines"];
        dofusDb.Maps[(16, -30)] = ["Fer à cheval"];
        dofusDb.Maps[(17, -29)] = ["Fer à cheval"];
        var lines = new[] { Cactus, Line("Phorreur méfiant", HuntDirection.Left, HuntMarker.White), Line("Fer à cheval", HuntDirection.Up, HuntMarker.White) };
        return new(3, 5, new(28, -28), [.. lines.Take(found + 1).Select((line, index) => index < found ? line with { Marker = HuntMarker.Yellow } : line)], 4);
    }

    private Task HandleAsync(HuntPanel panel, MapPosition? player)
    {
        page.Handle(new WatchEvent.HuntRead(new(default, panel, null), player, null));
        return SettleAsync();
    }

    private Task<ClueAnswer> FromLogoAsync(string clue) => NextStart().FindNearestAsync(Line(clue, HuntDirection.Down, HuntMarker.White), new(13, -65), HuntDirection.Down);

    private static HuntLine Validated(HuntLine line) => line with { Marker = HuntMarker.Blue, Status = HuntStatus.Validated };

    private static HuntLine Cactus => Line("Cactus sans épines", HuntDirection.Left, HuntMarker.White);

    private ClueBook NextStart() => dofusDb.Book(data.Directory.HuntCluesFile, clock);

    private static HuntLine Line(string name, HuntDirection direction, HuntMarker marker) => new([name], direction, marker);

    private static PixelImage Frame(PixelImage panel) => HuntScreen.Game(1800, 1000, panel, X, Y);

    private Task ShowAsync(PixelImage panel, MapPosition? player = null) => WatchAsync(Frame(panel), 14, player);

    private async Task WatchAsync(PixelImage frame, int looks, MapPosition? player = null)
    {
        for (var look = 0; look < looks; look++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(400));
            if (await watcher.ObserveAsync(frame) is not { } seen) continue;
            events.Add(seen);
            page.Handle(seen is WatchEvent.HuntRead read ? read with { Player = player } : seen);
            await SettleAsync();
        }
    }

    private async Task ResumeAsync()
    {
        TaskCompletionSource pause;
        lock (pauses) pause = pauses.Dequeue();
        pause.TrySetResult();
        await SettleAsync();
    }

    private async Task SettleAsync()
    {
        for (var wait = 0; wait < 100 && !page.Work.IsCompleted; wait++)
        {
            lock (pauses)
            {
                while (pauses.TryPeek(out var ended) && ended.Task.IsCompleted) pauses.Dequeue();
                if (pauses.Count > 0) return;
            }
            await Task.Delay(10);
        }
    }
}
