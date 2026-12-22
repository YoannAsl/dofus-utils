using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class StablePageTests : IDisposable
{
    private static readonly PixelImage Picture = new(10, 10);

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly StableStore stables;
    private readonly WrittenText screen = new();
    private readonly Notifications notifications = new();
    private readonly BreedingViewModel page;

    public StablePageTests()
    {
        database = data.Open();
        stables = new(database);
        page = new(stables, screen, notifications);
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void Typed_names_are_counted_completed_or_refused()
    {
        page.Stable.Draft = "mpoposauvsauv\r\nMPOPOSAUVSAUV FORORSAUVSAUV\nFAMDOAMAM…\nCOUCOU";

        Assert.Equal("4 montures lues, 3 couleurs", page.Stable.ReadText);
        Assert.Equal([("Pourpre", 2, 0), ("Orchidée", 0, 1), ("Amande-Dorée", 0, 1)], page.Stable.Inventory.SelectMany(generation => generation.Colours).Select(colour => (colour.Colour, colour.Males, colour.Females)).OrderByDescending(colour => colour.Males).ThenByDescending(colour => colour.Colour));
        Assert.Equal("1 nom coupé complété (2e parent = couleur de la monture)", page.Stable.CompletedText);
        Assert.Equal("Non pris en compte, à vérifier en jeu : COUCOU", page.Stable.RefusedText);
        Assert.Equal("mpoposauvsauv\r\nMPOPOSAUVSAUV FORORSAUVSAUV\nFAMDOAMAM…\nCOUCOU", new StableStore(database).Of(MountFamily.Dragodinde).Draft);
    }

    [Fact]
    public void A_pasted_list_says_what_its_author_could_not_read()
    {
        page.Stable.Draft = """{"mounts":["MPOPOSAUVSAUV"],"illisibles":["ligne 4"]}""";

        Assert.Equal(("1 monture lue, 1 couleur", "Signalés illisibles dans la liste collée : ligne 4"), (page.Stable.ReadText, page.Stable.ReportedText));
    }

    [Fact]
    public async Task Several_captures_add_their_names_and_share_one_report()
    {
        page.Stable.Draft = "MPOPOSAUVSAUV";
        page.Tab = BreedingTab.Plan;
        screen.Next.Enqueue(["FORORSAUVSAUV GEN. 5", "MP0POSAUVSAUV GEN. 5"]);
        screen.Next.Enqueue(["FAMAMSAUVSAUV GEN. 1", "MXXXXSAUVSAUV GEN. 1"]);
        screen.Next.Enqueue(["FAMAMSAUVSAUV GEN. 1", "MXXXXSAUVSAUV GEN. 1"]);

        await page.ReadImagesAsync([Picture, Picture]);

        Assert.Equal(BreedingTab.Stable, page.Tab);
        Assert.Equal("MPOPOSAUVSAUV\nFORORSAUVSAUV\nMPOPOSAUVSAUV\nFAMAMSAUVSAUV", page.Stable.Draft);
        Assert.Equal("3 montures ajoutées.", page.Stable.CaptureStatus);
        Assert.Equal("Corrigés, à vérifier : MP0POSAUVSAUV → MPOPOSAUVSAUV", page.Stable.CorrectedText);
        Assert.Equal("Illisibles, à ajouter à la main : MXXXXSAUVSAUV", page.Stable.UnreadableText);

        page.Family = MountFamily.Muldo;
        Assert.Null(page.Stable.CaptureStatus);
    }

    [Fact]
    public async Task A_capture_that_cannot_be_read_keeps_the_names()
    {
        page.Stable.Draft = "MPOPOSAUVSAUV";
        screen.Failure = new InvalidOperationException("moteur absent");

        await page.ReadImagesAsync([Picture]);

        Assert.Equal(("MPOPOSAUVSAUV", "Lecture impossible : moteur absent", null), (page.Stable.Draft, page.Stable.Problem, page.Stable.CaptureStatus));
    }

    [Fact]
    public void A_generation_is_ticked_whole_from_any_state()
    {
        page.Stable.IsForSuccess = true;
        var generation = page.Stable.Obtained[0];
        generation.Colours[0].IsObtained = true;
        Assert.Null(generation.AreObtained);

        generation.AreObtained = false;
        Assert.True(generation.AreObtained);
        Assert.All(generation.Colours, colour => Assert.True(colour.IsObtained));
        Assert.Equal("Naissances déjà obtenues · 60 couleurs à faire naître", page.Stable.MissingText);

        generation.AreObtained = false;
        Assert.False(generation.AreObtained);
    }

    [Fact]
    public async Task Computes_the_plan_and_follows_what_is_done()
    {
        page.Stable.Draft = "MPOPOSAUVSAUV FORORSAUVSAUV MORORSAUVSAUV FPOPOSAUVSAUV";
        await page.Stable.ComputeCommand.ExecuteAsync(null);

        Assert.Equal(BreedingTab.Plan, page.Tab);
        var section = Assert.IsType<PlanSectionViewModel>(page.Plan.Rows[0]);
        Assert.Equal(("0/2", "2 Orchidée-Pourpre"), (section.Progress, section.Targets));
        var pairing = Assert.IsType<PairingViewModel>(page.Plan.Rows[1]);
        Assert.Equal(("Orchidée-Pourpre", "42 %"), (pairing.Target, pairing.Chance));
        Assert.Equal("Mâle · Pourpre · capturé — cliquer pour copier", section.Pairings.First(row => row.Male.Name == "MPOPOSAUVSAUV").Male.ToolTip);

        pairing.IsDone = true;
        Assert.Equal(("1/2", "1 fait sur 2 accouplements. Après les naissances, recapture l’étable et recalcule."), (section.Progress, page.Plan.Summary));
        page.Plan.HidesDone = true;
        Assert.DoesNotContain(pairing, page.Plan.Rows);
        section.Pairings[1].IsDone = true;
        Assert.Equal([section, section.AllDone], page.Plan.Rows.Take(2));
        page.Plan.HidesDone = false;
        Assert.Equal([section, .. section.Pairings], page.Plan.Rows.Take(3));
    }

    [Fact]
    public async Task A_newer_plan_replaces_the_one_being_computed()
    {
        page.Stable.Draft = string.Join('\n', Enumerable.Repeat("MPOPOSAUVSAUV FORORSAUVSAUV MORORSAUVSAUV FPOPOSAUVSAUV FAMAMSAUVSAUV MDODOSAUVSAUV", 60));
        var first = page.Stable.ComputeCommand.ExecuteAsync(null);
        page.Stable.Draft = "MPOPOSAUVSAUV FORORSAUVSAUV";
        await page.Stable.ComputeCommand.ExecuteAsync(null);
        await first;

        Assert.Equal(2, stables.Of(MountFamily.Dragodinde).Plan!.Read);
        Assert.False(page.Stable.IsComputing);
    }

    [Fact]
    public async Task Says_why_no_plan_can_be_made()
    {
        Assert.False(page.Stable.ComputeCommand.CanExecute(null));
        page.Stable.Draft = "MPOPOSAUVSAUV";
        page.Stable.IsForSuccess = true;
        foreach (var generation in page.Stable.Obtained) generation.AreObtained = true;

        await page.Stable.ComputeCommand.ExecuteAsync(null);

        Assert.StartsWith("Mode succès : aucune couleur à obtenir.", page.Stable.Problem);
        Assert.False(page.Plan.HasPlan);
    }

    [Fact]
    public async Task Emptying_the_stable_can_be_undone()
    {
        page.Stable.Draft = "MPOPOSAUVSAUV FORORSAUVSAUV";
        await page.Stable.ComputeCommand.ExecuteAsync(null);

        page.Stable.ClearCommand.Execute(null);
        Assert.Equal(("", false, false), (page.Stable.Draft, page.Plan.HasPlan, page.Stable.ClearCommand.CanExecute(null)));

        notifications.UndoCommand.Execute(null);
        Assert.Equal(("MPOPOSAUVSAUV FORORSAUVSAUV", true), (page.Stable.Draft, page.Plan.HasPlan));
    }

    [Fact]
    public void Names_are_copied_as_the_game_expects_them()
    {
        var copied = "";
        page.CopyRequested += name => copied = name;
        page.CopyNameCommand.Execute(MountNameViewModel.Of("FORORSAUVSAUV", MountFamily.Dragodinde));

        Assert.Equal("FORORSAUVSAUV", copied);
    }
}
