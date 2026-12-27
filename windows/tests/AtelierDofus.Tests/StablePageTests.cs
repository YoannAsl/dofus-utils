using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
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
    private readonly BirthWatchByHand watch = new();
    private readonly PriceStore prices;
    private readonly BreedingViewModel page;
    private string clipboard = "";
    private bool isClipboardBusy;

    public StablePageTests()
    {
        database = data.Open();
        stables = new(database);
        prices = new(database);
        page = new(stables, prices, new(prices, new KnownItemStore(database)), screen, notifications, watch, name =>
        {
            if (!isClipboardBusy) clipboard = name;
            return !isClipboardBusy;
        });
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

    [Theory]
    [InlineData(Sex.Female, "Femelle")]
    [InlineData(Sex.Male, "Mâle")]
    public void The_page_a_theme_change_replaces_does_not_fight_with_the_new_one(Sex sex, string label) => AppThread.Run(() =>
    {
        page.Couples.Sex = sex;
        var replaced = new BreedingPage { DataContext = page };
        AppThread.LetBindingsUpdate();
        var shown = new BreedingPage { DataContext = page };
        AppThread.LetBindingsUpdate();

        Assert.Equal([label], ChosenSex(shown));
        Assert.Equal(sex, page.Couples.Sex);

        RadioButtons(shown).Single(button => button.Content is "Mâle").IsChecked = true;
        Assert.Equal((Sex.Male, 'M'), (page.Couples.Sex, page.Couples.BuiltName.Name[0]));
        Assert.Equal(["Mâle"], ChosenSex(shown));
        RadioButtons(shown).Single(button => button.Content is "Femelle").IsChecked = true;
        Assert.Equal((Sex.Female, 'F'), (page.Couples.Sex, page.Couples.BuiltName.Name[0]));
        GC.KeepAlive(replaced);
    });

    private static IEnumerable<object> ChosenSex(BreedingPage page) => RadioButtons(page).Where(button => button.Content is "Femelle" or "Mâle" && button.IsChecked == true).Select(button => button.Content);

    private static IEnumerable<RadioButton> RadioButtons(DependencyObject parent) =>
        LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>().SelectMany(child => child is RadioButton button ? [button] : RadioButtons(child));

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
    public async Task Captures_queued_behind_others_share_their_report_and_the_next_ones_start_clean()
    {
        await ReadTwoBatchesAsync();
        Assert.Equal(("2 montures ajoutées.", "Corrigés, à vérifier : MP0POSAUVSAUV → MPOPOSAUVSAUV", "Illisibles, à ajouter à la main : MXXXXSAUVSAUV"), (page.Stable.CaptureStatus, page.Stable.CorrectedText, page.Stable.UnreadableText));

        await page.ReadImagesAsync([Picture]);
        Assert.Equal(("1 monture ajoutée.", null, null), (page.Stable.CaptureStatus, page.Stable.CorrectedText, page.Stable.UnreadableText));
    }

    [Fact]
    public async Task A_batch_that_failed_still_says_so_after_the_one_queued_behind_it()
    {
        await ReadTwoBatchesAsync(Broken());
        Assert.Equal(("Lecture impossible : fichier illisible", "2 montures ajoutées."), (page.Stable.ReadingProblem, page.Stable.CaptureStatus));

        static IEnumerable<PixelImage> Broken()
        {
            yield return Picture;
            throw new InvalidOperationException("fichier illisible");
        }
    }

    [Fact]
    public async Task Emptying_the_stable_forgets_the_report_of_the_captures_read_before()
    {
        await ReadTwoBatchesAsync(secondBatch: EmptyTheStableFirst());
        Assert.Equal(("1 monture ajoutée.", null, null), (page.Stable.CaptureStatus, page.Stable.CorrectedText, page.Stable.UnreadableText));

        IEnumerable<PixelImage> EmptyTheStableFirst()
        {
            page.Stable.ClearCommand.Execute(null);
            yield return Picture;
        }
    }

    [Fact]
    public async Task A_capture_that_cannot_be_read_keeps_the_names()
    {
        page.Stable.Draft = "MPOPOSAUVSAUV";
        screen.Failure = new InvalidOperationException("moteur absent");

        await page.ReadImagesAsync([Picture]);

        Assert.Equal(("MPOPOSAUVSAUV", "Lecture impossible : moteur absent", null), (page.Stable.Draft, page.Stable.ReadingProblem, page.Stable.CaptureStatus));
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
        var section = page.Plan.Rows.OfType<PlanSectionViewModel>().Single();
        Assert.Equal(("0/2", "2 Orchidée-Pourpre"), (section.Progress, section.Targets));
        var pairing = page.Plan.Rows.OfType<PairingViewModel>().First();
        Assert.Equal(("Orchidée-Pourpre", "42 %"), (pairing.Target, pairing.Chance));
        Assert.Equal("Mâle · Pourpre · capturé — cliquer pour copier", section.Pairings.First(row => row.Male.Name == "MPOPOSAUVSAUV").Male.ToolTip);

        pairing.IsDone = true;
        Assert.Equal(("1/2", "1 fait sur 2 accouplements. Après les naissances, recapture l’étable et recalcule."), (section.Progress, page.Plan.Summary));
        page.Plan.HidesDone = true;
        Assert.DoesNotContain(pairing, page.Plan.Rows);
        section.Pairings[1].IsDone = true;
        Assert.Equal([section, section.AllDone], page.Plan.Rows.SkipWhile(row => row is G1Shopping).Take(2));
        page.Plan.HidesDone = false;
        Assert.Equal([section, .. section.Pairings], page.Plan.Rows.SkipWhile(row => row is G1Shopping).Take(3));
    }

    [Fact]
    public async Task Says_when_the_stable_or_the_aim_changed_since_the_plan()
    {
        page.Stable.Draft = "MPOPOSAUVSAUV FORORSAUVSAUV MORORSAUVSAUV FPOPOSAUVSAUV";
        await page.Stable.ComputeCommand.ExecuteAsync(null);
        page.Plan.Rows.OfType<PairingViewModel>().First().IsDone = true;
        page.Stable.Draft = "FPOPOSAUVSAUV\nMPOPOSAUVSAUV\nFORORSAUVSAUV\nMORORSAUVSAUV";
        Assert.False(page.Plan.IsOutdated);

        page.Stable.Draft += "\nFORPOPOPOOROR";
        Assert.True(page.Plan.IsOutdated);
        await page.Plan.Stable.ComputeCommand.ExecuteAsync(null);
        Assert.False(page.Plan.IsOutdated);

        page.Stable.IsForSuccess = true;
        Assert.True(page.Plan.IsOutdated);
        page.Stable.IsForGenetons = true;
        Assert.False(page.Plan.IsOutdated);
    }

    [Fact]
    public void A_plan_made_by_the_site_is_outdated_once_a_mount_of_it_is_gone()
    {
        page.Stable.Draft = "MPOPOSAUVSAUV FORORSAUVSAUV MAMAMSAUVSAUV";
        stables.SetPlan(MountFamily.Dragodinde, StablePlanner.Plan(new(MountFamily.Dragodinde, ["MPOPOSAUVSAUV", "FORORSAUVSAUV"])));
        Assert.False(page.Plan.IsOutdated);

        page.Stable.Draft = "MPOPOSAUVSAUV MAMAMSAUVSAUV";
        Assert.True(page.Plan.IsOutdated);
    }

    [Fact]
    public async Task The_mounts_to_capture_are_counted_before_the_pairings()
    {
        page.Stable.Draft = "MPOPOSAUVSAUV MPOPOSAUVSAUV MPOPOSAUVSAUV FORORSAUVSAUV";
        await page.Stable.ComputeCommand.ExecuteAsync(null);

        var wanted = stables.Of(MountFamily.Dragodinde).Plan!.Rebalance;
        Assert.NotEmpty(wanted);
        var shopping = Assert.IsType<G1Shopping>(page.Plan.Rows[0]);
        Assert.Equal($"{wanted.Sum(line => line.Females + line.Males)} G1 à capturer", shopping.Title);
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
        page.CopyNameCommand.Execute(MountNameViewModel.Of("FORORSAUVSAUV", MountFamily.Dragodinde));
        Assert.Equal(("FORORSAUVSAUV", "Nom copié · FORORSAUVSAUV"), (clipboard, notifications.Message));

        isClipboardBusy = true;
        page.CopyNameCommand.Execute(MountNameViewModel.Of("MPOPOSAUVSAUV", MountFamily.Dragodinde));
        Assert.Equal("Le presse-papiers est occupé, réessaie.", notifications.Message);
    }

    [Fact]
    public async Task The_clipboard_follows_the_plan_from_the_male_to_the_baby()
    {
        await ListenToOneCouple();
        var pairing = page.Plan.Rows.OfType<PairingViewModel>().Single();
        Assert.Equal(("MPOPOSAUVSAUV", "le mâle à chercher", true, false), (clipboard, page.Names.QueuedRole, pairing.IsMaleQueued, pairing.IsFemaleQueued));

        page.Names.NotePaste("MPOPOSAUVSAUV");
        Assert.Equal(("FORORSAUVSAUV", true), (clipboard, pairing.IsFemaleQueued));
        page.Names.NotePaste("FORORSAUVSAUV");
        Assert.Equal("FORORSAUVSAUV", clipboard);

        page.Names.NoteBirth(new("Orchidée et Pourpre", 6, "Pourpre", "Orchidée", Sex.Female, ParentSide.Left, Card: 2, Litter: 1));
        Assert.Equal(("FORPOPOPOOROR", "le nom du petit", true, false), (clipboard, page.Names.QueuedRole, pairing.IsDone, pairing.IsQueued));
        var birth = Assert.Single(page.Names.Births);
        Assert.Equal(("Orchidée-Pourpre ♀", "de Pourpre × Orchidée", clipboard, null), (birth.Colour, birth.Parents, birth.Copied?.Name, birth.Male));

        page.Names.NotePaste(clipboard);
        Assert.Equal("Tous les accouplements du plan sont faits.", AfterStep());

        string? AfterStep()
        {
            page.Names.Step(1);
            return notifications.Message;
        }
    }

    [Fact]
    public async Task A_new_plan_restarts_the_names_from_its_first_couple()
    {
        await ListenToOneCouple();
        page.Names.Step(1);
        Assert.Equal("FORORSAUVSAUV", clipboard);

        page.Stable.Draft = "MAMAMSAUVSAUV FDODOSAUVSAUV";
        await page.Stable.ComputeCommand.ExecuteAsync(null);

        Assert.Equal(("MAMAMSAUVSAUV", 0), (clipboard, page.Names.Queued?.Pairing));
        page.Stable.ClearCommand.Execute(null);
        Assert.Null(page.Names.Queued);
    }

    [Fact]
    public async Task Another_family_leaves_the_names_of_the_first_one()
    {
        await ListenToOneCouple();
        page.Family = MountFamily.Muldo;

        Assert.Null(page.Names.Queued);
        Assert.True(page.Names.IsListening);
        page.Names.ToggleCommand.Execute(null);
        Assert.Equal((false, false), (page.Names.IsListening, watch.IsRunning));
        page.Names.NotePaste("MPOPOSAUVSAUV");
        Assert.Null(page.Names.Queued);
    }

    [Fact]
    public async Task A_birth_whose_sex_is_unreadable_offers_both_names()
    {
        await ListenToOneCouple();
        page.Names.NoteBirth(new("Pourpre", 5, "Pourpre", "Orchidée", null, null, Card: 2, Litter: 1));
        var birth = page.Names.Births.Single();
        Assert.Equal((null, "MPOPOPOPOOROR", "FPOPOPOPOOROR", "Sexe du petit illisible : choisis le nom ci-dessous."), (birth.Copied, birth.Male?.Name, birth.Female?.Name, birth.Remark));

        page.CopyNameCommand.Execute(birth.Female!);
        Assert.Equal(("FPOPOPOPOOROR", NameRole.Baby), (clipboard, page.Names.Queued?.Role));
        page.Names.NoteBirth(new("??", null, "Pourpre", "Orchidée", null, null, Card: 4, Litter: 3));
        Assert.Equal("Naissance vue, mais couleur du petit illisible (« ?? »).", page.Names.Births[0].Remark);
    }

    [Fact]
    public void Says_why_a_couple_cannot_be_computed()
    {
        page.Couples.Father.Text = "MPOPOSAUVSAUV";
        Assert.Equal(("Mâle · Pourpre · capturé", "Nom de 13 lettres de la monture.", 0), (page.Couples.Father.Note, page.Couples.Mother.Note, page.Couples.Outcomes.Count));
        page.Couples.Mother.Text = "MORORSAUVSAUV";
        Assert.Equal(("Mâle · Orchidée · capturé — ce n’est pas une femelle.", true), (page.Couples.Mother.Note, page.Couples.Mother.IsWrong));
        page.Couples.Mother.Text = "FORORSAUVSAUV";
        Assert.Equal([("Orchidée-Pourpre", "42 %", "G6 · Réussie"), ("Pourpre", "29 %", "G5 · Comme le père"), ("Orchidée", "29 %", "G5 · Comme la mère")], page.Couples.Outcomes.Select(outcome => (outcome.Colour, outcome.Chance, outcome.Details)));
    }

    [Fact]
    public void Builds_the_name_of_a_mount()
    {
        var couples = page.Couples;
        Assert.Equal(13, couples.BuiltName.Name.Length);
        couples.Colour = MountFamily.Dragodinde.ColourOfType("ORPO");
        couples.Sex = Sex.Male;
        Assert.Equal("MORPOORORPOPO", couples.BuiltName.Name);
        couples.FirstParent = null;
        Assert.Equal("MORPOORORPOPO", couples.BuiltName.Name);
        couples.Colour = MountFamily.Dragodinde.ColourOfType("AMAM");
        Assert.Equal(("MAMAMSAUVSAUV", false), (couples.BuiltName.Name, couples.HasParents));
    }

    [Fact]
    public void A_fuel_price_updates_the_comparison_and_is_shared()
    {
        var fuels = page.Fuels;
        Assert.Equal($"0 / {fuels.Fuels.Count} prix renseignés", fuels.PricedText);
        fuels.Fuels[0].Price = 100;
        Assert.Equal(("500 k", "4 000 k", "Meilleur du palier"), (fuels.Fuels[0].CostText.Replace('\u202f', ' '), fuels.Fuels[0].TierText.Replace('\u202f', ' '), fuels.Fuels[0].BestText));
        fuels.Fuels[1].Price = 100;
        Assert.Equal((null, "Meilleur du palier", 100), (fuels.Fuels[0].BestText, fuels.Fuels[1].BestText, prices.Get(fuels.Fuels[1].Id)));
        fuels.Gauge = fuels.Gauges[1];
        Assert.StartsWith("0 / ", fuels.PricedText);
    }

    [Theory]
    [InlineData(0x56, true, false, false, GameKey.Paste)]
    [InlineData(0x56, false, false, false, null)]
    [InlineData(0x56, true, true, false, null)]
    [InlineData(0x77, false, false, false, GameKey.NextName)]
    [InlineData(0x77, false, true, false, GameKey.PreviousName)]
    [InlineData(0x77, false, false, true, null)]
    [InlineData(0x77, true, false, false, null)]
    public void Only_the_queue_keys_are_followed(int key, bool control, bool shift, bool alt, GameKey? expected) => Assert.Equal(expected, GameKeyboard.ActionOf(key, control, shift, alt));

    [Fact]
    public async Task Names_to_paste_are_offered_with_a_plan_and_stay_reachable_while_listening()
    {
        Assert.False(page.OffersNames);
        await ListenToOneCouple();
        Assert.True(page.OffersNames);

        page.Stable.ClearCommand.Execute(null);
        Assert.True(page.OffersNames);
        page.Family = MountFamily.Muldo;
        Assert.True(page.OffersNames);

        var told = new List<string?>();
        page.PropertyChanged += (_, change) => told.Add(change.PropertyName);
        page.Names.ToggleCommand.Execute(null);
        Assert.False(page.OffersNames);
        Assert.Contains(nameof(page.OffersNames), told);
    }

    [Fact]
    public async Task Mounts_that_cannot_be_used_are_pointed_out_until_corrected()
    {
        Assert.False(page.Stable.HasUnusedNames);
        page.Stable.Draft = "MPOPOSAUVSAUV COUCOU";
        Assert.True(page.Stable.HasUnusedNames);
        page.Stable.Draft = "MPOPOSAUVSAUV";
        Assert.False(page.Stable.HasUnusedNames);

        screen.Next.Enqueue(["FAMAMSAUVSAUV GEN. 1", "MXXXXSAUVSAUV GEN. 1"]);
        screen.Next.Enqueue(["FAMAMSAUVSAUV GEN. 1", "MXXXXSAUVSAUV GEN. 1"]);
        await page.ReadImagesAsync([Picture]);
        Assert.True(page.Stable.HasUnusedNames);
    }

    [Fact]
    public void The_family_is_chosen_in_a_list_that_outlives_a_theme_change() => AppThread.Run(() =>
    {
        var replaced = new BreedingPage { DataContext = page };
        AppThread.LetBindingsUpdate();
        var shown = new BreedingPage { DataContext = page };
        AppThread.LetBindingsUpdate();
        FamilyList(shown).SelectedItem = MountFamily.Volkorne;
        AppThread.LetBindingsUpdate();
        Assert.Same(MountFamily.Volkorne, page.Family);

        replaced.DataContext = null;
        AppThread.LetBindingsUpdate();
        Assert.Same(MountFamily.Volkorne, page.Family);
        page.Family = MountFamily.Muldo;
        AppThread.LetBindingsUpdate();
        Assert.Same(MountFamily.Muldo, FamilyList(shown).SelectedItem);
    });

    private static ComboBox FamilyList(BreedingPage page) => Lists(page).Single(list => AutomationProperties.GetName(list) == "Famille de montures");

    private static IEnumerable<ComboBox> Lists(DependencyObject parent) =>
        LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>().SelectMany(child => child is ComboBox list ? [list] : Lists(child));

    private async Task ReadTwoBatchesAsync(IEnumerable<PixelImage>? firstBatch = null, IEnumerable<PixelImage>? secondBatch = null)
    {
        var ready = new TaskCompletionSource();
        screen.Answers = ready.Task;
        var first = page.ReadImagesAsync(firstBatch ?? [Picture]);
        var second = page.ReadImagesAsync(secondBatch ?? [Picture]);
        screen.Next.Enqueue(["MP0POSAUVSAUV GEN. 5", "MXXXXSAUVSAUV GEN. 1"]);
        screen.Next.Enqueue(["MP0POSAUVSAUV GEN. 5", "MXXXXSAUVSAUV GEN. 1"]);
        screen.Next.Enqueue(["FAMAMSAUVSAUV GEN. 1"]);
        ready.SetResult();
        await Task.WhenAll(first, second);
    }

    private async Task ListenToOneCouple()
    {
        page.Stable.Draft = "MPOPOSAUVSAUV FORORSAUVSAUV";
        await page.Stable.ComputeCommand.ExecuteAsync(null);
        page.Names.ToggleCommand.Execute(null);
        Assert.True(watch.IsRunning);
    }

    private sealed class BirthWatchByHand : IBirthWatch
    {
        public bool IsRunning { get; private set; }

        public void Start(IBirthWatchListener listener) => IsRunning = true;

        public void Stop() => IsRunning = false;

        public void Dispose() => Stop();
    }
}
