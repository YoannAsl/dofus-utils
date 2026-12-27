using System.Windows;
using System.Windows.Controls;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Tests;

public sealed class ShatterCalculatorTests : IDisposable
{
    private const int VitalityRune = 1523;
    private const int StrengthRune = 1519;

    private static readonly GameItem Ring = new(7, "Anneau Brûlé", 60, HasRecipe: true);

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private readonly TradeLog log;
    private readonly FakeDofusDb dofusDb = new((7, "anneau brule", "Anneau Brûlé"), (8, "anneau brise", "Anneau Brisé"));
    private readonly WrittenText screen = new();
    private readonly ShatterCalculatorViewModel page;
    private ShatterNote? noted;

    public ShatterCalculatorTests()
    {
        dofusDb.Effects[7] = [new(125, 30, 50, 11), new(118, 5, 0, 10)];
        dofusDb.Recipes[7] = [(300, 2)];
        database = data.Open();
        prices = new(database);
        log = new(database, prices);
        prices.Set(VitalityRune, 10);
        prices.Set(StrengthRune, 100);
        var book = new PriceBook(prices, new KnownItemStore(database));
        var client = dofusDb.Client();
        page = new(log, prices, book, new CraftCosts(client, book), client, new(client, new ItemCatalogue(client, data.Directory.CatalogueFile)), screen, note => noted = note);
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void Shows_the_result_of_the_chosen_item_and_notes_its_runes()
    {
        page.Picker.PickCommand.Execute(Ring);

        Assert.Equal(["40", "5"], page.Lines.Select(line => line.JetText));
        Assert.Equal(1, page.Lines[1].Rank);
        Assert.EndsWith(" de runes, moins 2 % de taxe. Focus Force", page.BestNote);
        page.NoteCommand.Execute(null);
        var focused = Assert.Single(noted!.Runes);
        Assert.Equal((StrengthRune, 100.0), (focused.Rune.Id, noted.Coefficient));

        page.Focus = page.FocusChoices[0];
        page.NoteCommand.Execute(null);
        Assert.Equal([VitalityRune, StrengthRune], noted!.Runes.Select(rune => rune.Rune.Id));
    }

    [Fact]
    public void Remembers_the_coefficient_of_each_item()
    {
        page.Picker.PickCommand.Execute(Ring);
        page.CoefficientText = "87,5";
        page.RememberCoefficientCommand.Execute(null);
        page.Picker.PickCommand.Execute(new GameItem(8, "Anneau Brisé"));
        Assert.Equal("100", page.CoefficientText);
        page.Picker.PickCommand.Execute(Ring);
        Assert.Equal(("87,5", 87.5), (page.CoefficientText, log.CoefficientOf(7)));
    }

    [Fact]
    public void Only_a_typed_coefficient_is_saved_even_when_it_is_the_default()
    {
        page.Picker.PickCommand.Execute(Ring);
        Assert.Equal("100", page.CoefficientText);
        page.RememberCoefficientCommand.Execute(null);
        Assert.Null(log.CoefficientOf(7));

        page.CoefficientText = "10";
        page.CoefficientText = "100";
        page.RememberCoefficientCommand.Execute(null);
        Assert.Equal(100, log.CoefficientOf(7));
    }

    [Fact]
    public void Counts_the_craft_cost_of_an_unpriced_item_without_saving_it_as_its_price()
    {
        prices.Set(300, 40);
        page.Picker.PickCommand.Execute(Ring);
        var best = NetOfTax(page.Forecast!.Best!.Value.Value);
        Assert.Equal((null, null), (prices.Get(7), page.Price));
        Assert.Equal((best - 80, "Face au coût de craft : 80 k. Aucun prix HDV enregistré."), (page.Profit, page.ProfitNote));
        page.NoteCommand.Execute(null);
        Assert.Equal(80, noted!.UnitCost);

        prices.Set(300, 50);
        Assert.Equal(best - 100, page.Profit);

        prices.Set(7, 500);
        Assert.Equal((500L, best - 500, null), (page.Price, page.Profit, page.ProfitNote));

        prices.Set(7, null);
        prices.Set(300, null);
        Assert.Equal((null, "Renseigne le prix de l’objet."), (page.Profit, page.ProfitNote));
    }

    [Fact]
    public void A_typed_jet_counts_at_once_and_returns_to_its_range_on_leaving_the_field()
    {
        page.Picker.PickCommand.Execute(Ring);
        var before = page.Lines[0].RunesText;
        page.Lines[0].JetText = "400";
        Assert.NotEqual(before, page.Lines[0].RunesText);
        page.Lines[0].FinishJetCommand.Execute(null);
        Assert.Equal("50", page.Lines[0].JetText);
        page.UseJetsCommand.Execute(ShatterJet.Min);
        Assert.Equal(["30", "5"], page.Lines.Select(line => line.JetText));
    }

    [Theory]
    [InlineData("0", "Le coefficient doit être un nombre supérieur à 0.", true)]
    [InlineData("abc", "Le coefficient doit être un nombre supérieur à 0.", true)]
    [InlineData("", "Renseigne le coefficient pour connaître le gain.", false)]
    public void A_coefficient_that_cannot_be_used_says_why(string typed, string expected, bool isMarked)
    {
        page.Picker.PickCommand.Execute(Ring);
        page.CoefficientText = typed;
        Assert.Equal((expected, isMarked), (Assert.Single(page.Conclusions).Text, page.CoefficientProblem is not null));
        page.CoefficientText = "80";
        Assert.Null(page.CoefficientProblem);
    }

    [Fact]
    public void An_item_opened_from_another_page_leads_back_until_another_one_is_chosen()
    {
        var returns = 0;
        page.Open(Ring);
        page.OfferWayBack("Prix", () => returns++);
        Assert.Equal(("Anneau Brûlé", "Retour à « Prix »"), (page.Item?.Name, page.BackText));
        page.GoBackCommand.Execute(null);
        Assert.Equal((1, null), (returns, page.BackText));

        page.Open(Ring);
        page.OfferWayBack("Prix", () => returns++);
        page.Picker.PickCommand.Execute(Ring with { Id = 8, Name = "Anneau Brisé" });
        Assert.Null(page.BackText);
    }

    [Fact]
    public void A_malus_shows_its_sign_and_never_changes_the_result()
    {
        const int noRuneEffect = 154;
        page.Picker.PickCommand.Execute(Ring);
        var withoutMalus = page.BestText;

        dofusDb.Effects[8] = [.. dofusDb.Effects[7], new(noRuneEffect, 16, 20, 14)];
        page.Picker.PickCommand.Execute(new GameItem(8, "Anneau Brisé"));
        var malus = page.Lines[2];
        Assert.Equal(("-20", "-18", "-16"), (malus.LowestText, malus.JetText, malus.HighestText));

        malus.DecreaseCommand.Execute(null);
        Assert.Equal("-19", malus.JetText);
        malus.IncreaseCommand.Execute(null);
        malus.IncreaseCommand.Execute(null);
        Assert.Equal("-17", malus.JetText);
        malus.JetText = "19";
        malus.FinishJetCommand.Execute(null);
        Assert.Equal("-19", malus.JetText);
        malus.JetText = "-40";
        malus.FinishJetCommand.Execute(null);
        Assert.Equal("-20", malus.JetText);

        Assert.Equal((withoutMalus, ""), (page.BestText, malus.RunesText));
    }

    [Fact]
    public void An_exo_offers_only_the_characteristics_left()
    {
        page.Picker.PickCommand.Execute(Ring);
        page.AddExoCommand.Execute(null);
        var exo = page.Lines[2];
        Assert.DoesNotContain(exo.ExoChoices, rune => rune.Id is VitalityRune or StrengthRune);
        exo.Rune = exo.ExoChoices.First(rune => rune.Effect!.Label == "PA");
        Assert.EndsWith(" k · 1 prix manquant", page.TotalText);
        page.RemoveExoCommand.Execute(exo);
        Assert.Equal(2, page.Lines.Count);
    }

    [Fact]
    public void A_missing_rune_price_leaves_a_lower_bound_and_is_named()
    {
        prices.Set(7, 1_000_000);
        log.SaveCoefficient(7, 100);
        page.Picker.PickCommand.Execute(Ring);
        var complete = (page.Forecast!.Rows[1].WithFocus.Kamas, page.BestText);
        Assert.Equal((false, null), (page.IsIncomplete, page.MissingText));

        prices.Set(VitalityRune, null);
        Assert.Equal((true, "1 prix manquant : Vi", page.Lines[0]), (page.IsIncomplete, page.MissingText, page.FirstUnpriced));
        Assert.Equal(($"≥ {complete.BestText}", NetOfTax(complete.Kamas!.Value) - 1_000_000), (page.BestText, page.Profit));
        Assert.EndsWith("Focus Force", page.BestNote);
        Assert.StartsWith("≤ ", page.BreakEvenText);
        Assert.Equal("À confirmer avec les prix manquants.", page.BreakEvenNote);
        Assert.StartsWith("≥ ", page.TotalText);
        Assert.Null(page.Lines[1].Rank);

        prices.Set(StrengthRune, null);
        Assert.Equal(("–", "Prix requis · 2 prix manquants", "2 prix manquants : Vi, Fo"), (page.BestText, page.TotalText, page.MissingText));
    }

    [Fact]
    public void Says_first_whether_shattering_pays()
    {
        log.SaveCoefficient(7, 100);
        prices.Set(7, 10);
        prices.Set(300, 1_000_000);
        page.Picker.PickCommand.Execute(Ring);
        var (purchase, craft) = (page.Conclusions[0], page.Conclusions[1]);
        Assert.Equal((2, true, false, true), (page.Conclusions.Count, purchase.IsGain, craft.IsGain, craft.IsLoss));
        Assert.Matches(@"^Achète-le pour le briser : \+.+ k en le brisant\.$", purchase.Text);
        Assert.Matches(@"^Ne le crafte pas pour le briser : -.+ k en le brisant\.$", craft.Text);

        prices.Set(7, (long)NetOfTax(page.Forecast!.Best!.Value.Value));
        Assert.Matches(@"^Ni gain ni perte : 0.k en le brisant\.$", page.Conclusions[0].Text);
    }

    [Fact]
    public void Gives_no_verdict_that_a_missing_price_could_reverse()
    {
        log.SaveCoefficient(7, 100);
        prices.Set(7, 1_000_000);
        prices.Set(VitalityRune, null);
        page.Picker.PickCommand.Execute(Ring);
        var unsure = Assert.Single(page.Conclusions);
        Assert.Equal((false, false), (unsure.IsGain, unsure.IsLoss));
        Assert.StartsWith("À confirmer avec les prix manquants : au moins -", unsure.Text);

        prices.Set(7, 10);
        Assert.True(page.Conclusions[0].IsGain);
        Assert.StartsWith("Achète-le pour le briser : au moins +", page.Conclusions[0].Text);

        prices.Set(7, null);
        Assert.Equal("Renseigne le prix de l’objet pour connaître le gain.", Assert.Single(page.Conclusions).Text);
        prices.Set(StrengthRune, null);
        Assert.Equal("Renseigne le prix des runes pour connaître le gain.", Assert.Single(page.Conclusions).Text);
    }

    [Fact]
    public void The_usual_coefficient_gives_no_verdict_until_it_is_typed()
    {
        prices.Set(7, 10);
        page.Picker.PickCommand.Execute(Ring);
        Assert.False(page.Conclusions[0].IsGain);
        Assert.StartsWith("À confirmer avec le coefficient affiché en jeu : +", page.Conclusions[0].Text);

        Assert.Equal((false, "À comparer au coefficient affiché en jeu."), (page.IsCoefficientKnown, page.BreakEvenNote));

        page.CoefficientText = "";
        Assert.Equal("Renseigne le coefficient pour connaître le gain.", Assert.Single(page.Conclusions).Text);
        page.CoefficientText = "100";
        Assert.True(page.Conclusions[0].IsGain);
        Assert.Equal((true, "Le coefficient actuel est rentable."), (page.IsCoefficientKnown, page.BreakEvenNote));
        page.RememberCoefficientCommand.Execute(null);
        Assert.True(page.Conclusions[0].IsGain);
    }

    [Fact]
    public void A_gain_has_no_colour_until_it_is_settled() => AppThread.Run(() =>
    {
        var gain = new GainText { Value = 5, IsSettled = false };
        Assert.StartsWith("+5", gain.Text);
        Assert.Equal(DependencyProperty.UnsetValue, gain.ReadLocalValue(TextBlock.ForegroundProperty));
        gain.IsSettled = true;
        Assert.NotEqual(DependencyProperty.UnsetValue, gain.ReadLocalValue(TextBlock.ForegroundProperty));
    });

    [Fact]
    public async Task A_capture_fills_the_jets_and_names_the_ones_it_missed()
    {
        screen.Lines = ["Anneau Brûlé", "Niveau 60", "12 Force", "1 PA"];
        await page.ReadImageAsync(new PixelImage(10, 10));

        Assert.Equal(["40", "12", "1"], page.Lines.Select(line => line.JetText));
        Assert.Equal([true, false, false], page.Lines.Select(line => line.IsUnread));
        Assert.Equal("Jets lus sur la capture. 1 exo ajouté. Non lu : Vitalité. Vérifie ce jet.", page.Status);
    }

    [Theory]
    [InlineData("60", "70", "50")]
    [InlineData("20", "10", "30")]
    public async Task A_captured_jet_outside_its_range_changes_only_when_it_is_typed(string captured, string typed, string limited)
    {
        screen.Lines = ["Anneau Brûlé", "Niveau 60", $"{captured} Vitalité", "5 Force"];
        await page.ReadImageAsync(new PixelImage(10, 10));
        var line = page.Lines[0];

        line.FinishJetCommand.Execute(null);
        Assert.Equal((captured, long.Parse(captured)), (line.JetText, line.Line.Jet));

        line.JetText = typed;
        line.FinishJetCommand.Execute(null);
        Assert.Equal((limited, long.Parse(limited)), (line.JetText, line.Line.Jet));
    }

    [Fact]
    public async Task An_unknown_capture_keeps_its_jets_for_the_item_picked_next()
    {
        screen.Lines = ["Bague Perdue", "12 Force"];
        await page.ReadImageAsync(new PixelImage(10, 10));
        Assert.StartsWith("« Bague Perdue » non reconnu.", page.Status);
        page.Picker.PickCommand.Execute(Ring);
        Assert.Equal("12", page.Lines[1].JetText);
    }

    [Fact]
    public async Task A_capture_waits_for_its_item_while_DofusDb_is_down()
    {
        await CaptureWhileTheItemIsUnavailableAsync();
        page.Picker.PickCommand.Execute(Ring);
        Assert.Equal("Réessayer", page.EmptyAction);

        dofusDb.FailsAfter = null;
        page.Picker.PickCommand.Execute(Ring);
        Assert.Equal("12", page.Lines[1].JetText);
        page.Picker.PickCommand.Execute(Ring);
        Assert.Equal("5", page.Lines[1].JetText);
    }

    [Fact]
    public async Task A_capture_that_failed_is_not_applied_to_another_item()
    {
        dofusDb.Effects[8] = dofusDb.Effects[7];
        await CaptureWhileTheItemIsUnavailableAsync();

        dofusDb.FailsAfter = null;
        page.Picker.PickCommand.Execute(new GameItem(8, "Anneau Brisé"));
        Assert.Equal("5", page.Lines[1].JetText);
        page.Picker.PickCommand.Execute(Ring);
        Assert.Equal("5", page.Lines[1].JetText);
    }

    [Fact]
    public async Task A_new_capture_replaces_the_one_that_failed()
    {
        await CaptureWhileTheItemIsUnavailableAsync();

        dofusDb.FailsAfter = null;
        screen.Lines = ["Rien à lire"];
        await page.ReadImageAsync(new PixelImage(10, 10));
        page.Picker.PickCommand.Execute(Ring);
        Assert.Equal("5", page.Lines[1].JetText);
    }

    [Fact]
    public void An_item_that_could_not_be_read_can_be_tried_again()
    {
        Assert.Equal((true, null), (page.EmptyMessage is not null, page.EmptyAction));
        dofusDb.IsOffline = true;
        page.Picker.PickCommand.Execute(Ring);
        Assert.Equal(("DofusDB ne répond pas : réessaie dans un instant pour voir Anneau Brûlé.", "Réessayer"), (page.EmptyMessage, page.EmptyAction));

        dofusDb.IsOffline = false;
        page.RetryCommand.Execute(null);
        Assert.Equal(("Anneau Brûlé", null, null), (page.Item?.Name, page.EmptyMessage, page.EmptyAction));
    }

    private static double NetOfTax(double amount) => amount - Math.Ceiling(amount * 0.02);

    private async Task CaptureWhileTheItemIsUnavailableAsync()
    {
        screen.Lines = ["Anneau Brûlé", "Niveau 60", "12 Force"];
        dofusDb.FailsAfter = dofusDb.Requests + 1;
        await page.ReadImageAsync(new PixelImage(10, 10));
        Assert.Equal("Réessayer", page.EmptyAction);
    }
}
