using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Tests;

public sealed class ItemDetailTests : IDisposable
{
    private const int VitalityRune = 1523;
    private const int StrengthRune = 1519;
    private const int RingType = 9;

    private static readonly GameItem Ring = new(7, "Anneau Brûlé", TypeId: RingType, HasRecipe: true);

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private readonly TradeLog log;
    private readonly FakeDofusDb dofusDb = new((7, "anneau brule", "Anneau Brûlé"), (289, "ble", "Blé"));
    private readonly PricesViewModel page;
    private readonly ShatterCalculatorViewModel calculator;
    private (int Id, long? Price)? sold;

    public ItemDetailTests()
    {
        dofusDb.Types[7] = RingType;
        dofusDb.Effects[7] = [new(125, 30, 50, 11), new(118, 5, 0, 10), new(154, 16, 20, 14)];
        dofusDb.Recipes[7] = [(300, 2), (301, 1)];
        database = data.Open();
        prices = new(database);
        log = new(database, prices);
        prices.Set(VitalityRune, 10);
        prices.Set(StrengthRune, 100);
        prices.Set(300, 40);
        prices.Set(301, 20);
        var knownItems = new KnownItemStore(database);
        var book = new PriceBook(prices, knownItems);
        var client = dofusDb.Client();
        calculator = new(log, prices, book, new CraftCosts(client, book), client, new(client, new ItemCatalogue(client, data.Directory.CatalogueFile)), new WrittenText(), _ => { });
        page = new(client, prices, knownItems, new(database, prices, log), new(database), new(), log, calculator.Open, (item, price) => sold = (item.Id, price));
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    private ItemDetailViewModel Open(GameItem? item = null)
    {
        page.OpenFrom("Liste de craft", item ?? Ring, () => { });
        return page.Detail!;
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(37.5, false)]
    [InlineData(250, true)]
    public void Shattering_is_worth_the_same_as_on_the_full_page(double coefficient, bool missesPrice)
    {
        log.SaveCoefficient(7, coefficient);
        if (missesPrice) prices.Set(VitalityRune, null);
        var detail = Open();
        page.OpenShatterCommand.Execute(detail.Item);

        Assert.Equal("Anneau Brûlé", calculator.Item!.Name);
        Assert.Equal((calculator.BestText, $"{calculator.BestNote}, jets moyens.", calculator.MissingText), (detail.ShatterText, detail.ShatterNote, detail.MissingRunes));
        Assert.Equal(missesPrice, detail.ShatterText.StartsWith('≥'));
    }

    [Theory]
    [InlineData(100, null)]
    [InlineData(1, null)]
    [InlineData(250, VitalityRune)]
    [InlineData(250, 301)]
    public void The_gain_on_a_craft_is_the_same_as_on_the_full_page(double coefficient, int? unpriced)
    {
        log.SaveCoefficient(7, coefficient);
        prices.Set(7, 200);
        if (unpriced is { } id) prices.Set(id, null);
        var detail = Open();
        page.OpenShatterCommand.Execute(detail.Item);

        var craft = calculator.Conclusions.Single(conclusion => conclusion.Case == "Si tu le craftes");
        Assert.Contains($"{craft.Amount}{craft.Rest.TrimEnd('.')}", detail.CraftAnswer);
    }

    [Fact]
    public void Buying_at_the_break_even_coefficient_repays_the_price_once_the_tax_is_paid()
    {
        log.SaveCoefficient(7, 100);
        prices.Set(7, 100_000);
        page.OpenShatterCommand.Execute(Open().Item);
        var threshold = long.Parse(string.Concat(calculator.BreakEvenText.Where(char.IsDigit)));

        calculator.CoefficientText = $"{threshold * 1.01}";
        Assert.True(calculator.Conclusions[0].IsGain);
        calculator.CoefficientText = $"{threshold * 0.99}";
        Assert.True(calculator.Conclusions[0].IsLoss);
    }

    [Fact]
    public void A_coefficient_typed_here_is_the_one_of_the_full_page()
    {
        log.SaveCoefficient(7, 100);
        var detail = Open();
        page.OpenShatterCommand.Execute(detail.Item);
        detail.CoefficientText = "42,5";
        detail.RememberCoefficientCommand.Execute(null);
        Assert.Equal((42.5, "42,5", calculator.BestText), (log.CoefficientOf(7), calculator.CoefficientText, detail.ShatterText));
    }

    [Fact]
    public void Offline_it_offers_to_try_again()
    {
        log.SaveCoefficient(7, 100);
        dofusDb.IsOffline = true;
        prices.Set(7, 200);
        var detail = Open();
        Assert.Equal(("Recette et brisage indisponibles : DofusDB ne répond pas.", "Recette indisponible.", null), (detail.FailureText, detail.CraftNote, detail.OwnedAnswer));

        dofusDb.IsOffline = false;
        detail.RetryCommand.Execute(null);
        Assert.Equal((null, true, 2), (detail.FailureText, detail.CanShatter, detail.Ingredients.Count));
        Assert.NotNull(detail.OwnedAnswer);
    }

    [Fact]
    public void Never_advises_against_the_craft_while_the_shattering_is_unknown()
    {
        log.SaveCoefficient(7, 100);
        prices.Set(7, 50);
        dofusDb.FailsAfter = dofusDb.Requests;
        var detail = Open();
        Assert.Equal((false, true), (detail.HasRecipeFailed, detail.HasShatterFailed));
        Assert.Equal("-51 k en le vendant.", Plain(detail.CraftAnswer));

        dofusDb.FailsAfter = int.MaxValue;
        detail.RetryCommand.Execute(null);
        Assert.StartsWith("Crafte-le pour le briser : +", Plain(detail.CraftAnswer));
    }

    [Fact]
    public void A_missing_rune_leads_to_its_price_once()
    {
        prices.Set(StrengthRune, null);
        page.OpenShatterCommand.Execute(Open().Item);
        Assert.Null(calculator.TakeMissingPrice());

        page.OpenMissingRuneCommand.Execute(page.Detail!.Item);
        Assert.Equal(StrengthRune, calculator.TakeMissingPrice()?.Rune?.Id);
        Assert.Null(calculator.TakeMissingPrice());
    }

    [Fact]
    public void Notes_the_sale_of_the_item_at_its_saved_price()
    {
        page.NoteSaleCommand.Execute(Open().Item);
        Assert.Equal((7, null), sold);
        prices.Set(7, 200);
        page.NoteSaleCommand.Execute(page.Detail!.Item);
        Assert.Equal((7, 200L), sold);
    }

    [Fact]
    public void Says_what_pays_most_for_an_item_owned_and_for_one_to_craft()
    {
        log.SaveCoefficient(7, 100);
        prices.Set(7, 200);
        var detail = Open();
        Assert.Equal((true, false, "196 k", "100 k"), (detail.IsShatterBest, detail.IsSaleBest, Plain(detail.SaleText), Plain(detail.CraftText)));
        Assert.StartsWith("Brise-le : ", detail.OwnedAnswer);
        Assert.StartsWith("Crafte-le pour le briser : +", detail.CraftAnswer);
        Assert.EndsWith("+96 k en le vendant.", Plain(detail.CraftAnswer));

        prices.Set(7, 10_000_000);
        Assert.Equal((false, true), (detail.IsShatterBest, detail.IsSaleBest));
        Assert.StartsWith("Vends-le : ", detail.OwnedAnswer);
        Assert.StartsWith("Crafte-le pour le vendre : +9 799 900 k en le vendant, ", Plain(detail.CraftAnswer));

        prices.Set(301, 20_000_000);
        Assert.StartsWith("Ne le crafte pas : -", detail.CraftAnswer);
    }

    [Fact]
    public void The_tax_counts_on_the_runes_as_on_the_sale()
    {
        log.SaveCoefficient(7, 1000);
        var detail = Open();
        page.OpenShatterCommand.Execute(detail.Item);
        prices.Set(7, (long)calculator.Forecast!.Best!.Value.Value);
        Assert.Equal("La vente et le brisage rapportent autant.", detail.OwnedAnswer);
        Assert.Equal((false, false, detail.SaleText), (detail.IsSaleBest, detail.IsShatterBest, detail.ShatterText));
    }

    [Fact]
    public void Without_a_saved_coefficient_it_gives_the_one_that_beats_the_sale()
    {
        prices.Set(7, 200);
        var detail = Open();
        Assert.Equal(("", "–", false, false), (detail.CoefficientText, detail.ShatterText, detail.IsShatterBest, detail.IsSaleBest));
        Assert.Equal("Coefficient inconnu. Saisis celui affiché en jeu.", detail.ShatterNote);
        Assert.Matches("^Brise-le si le coefficient dépasse environ \\d+ %, sinon vends-le\\.$", detail.OwnedAnswer);
        Assert.Equal("Crafte-le, c’est rentable : +96 k en le vendant.", Plain(detail.CraftAnswer));
        Assert.Null(log.CoefficientOf(7));
        detail.RememberCoefficientCommand.Execute(null);
        Assert.Null(log.CoefficientOf(7));

        var threshold = int.Parse(System.Text.RegularExpressions.Regex.Match(detail.OwnedAnswer!, "\\d+").Value);
        detail.CoefficientText = $"{threshold + 1}";
        Assert.True(detail.IsShatterBest);
        detail.CoefficientText = $"{threshold - 1}";
        Assert.True(detail.IsSaleBest);
    }

    [Fact]
    public void Missing_prices_leave_bounds_and_no_unsure_choice()
    {
        log.SaveCoefficient(7, 100);
        prices.Set(7, 10_000_000);
        prices.Set(VitalityRune, null);
        prices.Set(301, null);
        var detail = Open();
        Assert.Equal((false, false, "≥ 80 k", "1 prix manquant dans la recette."), (detail.IsShatterBest, detail.IsSaleBest, Plain(detail.CraftText), Plain(detail.CraftNote)));
        Assert.Equal("La vente est devant pour l’instant, à confirmer avec les prix de runes manquants.", detail.OwnedAnswer);
        Assert.Equal("À confirmer avec les prix manquants : au mieux +9 799 920 k en le vendant.", Plain(detail.CraftAnswer));

        prices.Set(7, 10);
        Assert.True(detail.IsShatterBest);
        Assert.StartsWith("Brise-le : au moins ", detail.OwnedAnswer);

        prices.Set(7, null);
        Assert.Equal((false, "Renseigne le prix HDV pour comparer."), (detail.IsShatterBest, detail.OwnedAnswer));
    }

    [Fact]
    public void An_item_that_is_neither_crafted_nor_shattered_only_has_its_price()
    {
        prices.Set(289, 100);
        var detail = Open(new(289, "Blé", 1, TypeId: 34));
        Assert.Equal((false, null, null, false, "98 k"), (detail.CanShatter, detail.OwnedAnswer, detail.CraftAnswer, detail.IsSaleBest, Plain(detail.SaleText)));
    }

    [Fact]
    public void Says_how_old_an_old_price_is()
    {
        log.SaveCoefficient(7, 100);
        prices.Restore(7, (200, DateTimeOffset.UtcNow.AddDays(-9)));
        prices.Restore(StrengthRune, (100, DateTimeOffset.UtcNow.AddDays(-20)));
        prices.Restore(301, (20, DateTimeOffset.UnixEpoch));
        var detail = Open();
        Assert.Equal(("Prix vu il y a 9 j.", "Plus ancien prix : il y a 20 j.", "Des prix sont sans date."), (detail.SaleAge, detail.ShatterAge, detail.CraftAge));
        prices.Set(7, 210);
        Assert.Null(detail.SaleAge);
    }

    [Fact]
    public void Advises_the_craft_as_soon_as_its_profit_is_certain()
    {
        log.SaveCoefficient(7, 100);
        var detail = Open();
        prices.Set(7, 10_000);
        prices.Set(VitalityRune, null);
        Assert.Equal((false, false), (detail.IsSaleBest, detail.IsShatterBest));
        Assert.StartsWith("Crafte-le, c’est rentable : +9 700 k en le vendant, au moins +", Plain(detail.CraftAnswer));

        prices.Set(301, 9_720);
        Assert.StartsWith("À confirmer avec les prix manquants : 0 k en le vendant, au moins -", Plain(detail.CraftAnswer));

        prices.Set(301, 100_000);
        Assert.StartsWith("À confirmer avec les prix manquants : -90 280 k en le vendant, au moins -", Plain(detail.CraftAnswer));

        prices.Set(VitalityRune, 10);
        Assert.StartsWith("Ne le crafte pas : ", Plain(detail.CraftAnswer));

        prices.Set(300, null);
        Assert.StartsWith("Ne le crafte pas : au mieux -90 200 k en le vendant, au mieux -", Plain(detail.CraftAnswer));
    }

    [Fact]
    public void An_answer_that_rests_on_an_old_price_says_so()
    {
        log.SaveCoefficient(7, 100);
        prices.Set(7, 200);
        var detail = Open();
        Assert.Equal((null, null), (detail.OwnedWarning, detail.CraftWarning));

        prices.Restore(300, (40, DateTimeOffset.UtcNow.AddDays(-9)));
        Assert.Null(detail.OwnedWarning);
        Assert.Equal("À revérifier : un prix a été vu il y a 9 j.", detail.CraftWarning);

        prices.Restore(StrengthRune, (100, DateTimeOffset.UtcNow.AddDays(-45)));
        Assert.Equal("À revérifier : un prix a été vu il y a 45 j.", detail.OwnedWarning);
        Assert.Equal("À revérifier : un prix a été vu il y a 45 j.", detail.CraftWarning);

        prices.Set(7, null);
        Assert.Null(detail.OwnedWarning);
    }

    [Theory]
    [InlineData(Bound.Exact, Bound.Exact, Bound.Exact)]
    [InlineData(Bound.AtLeast, Bound.Exact, Bound.AtLeast)]
    [InlineData(Bound.Exact, Bound.AtLeast, Bound.AtMost)]
    [InlineData(Bound.AtLeast, Bound.AtLeast, null)]
    [InlineData(Bound.AtLeast, Bound.AtMost, Bound.AtLeast)]
    public void A_difference_keeps_only_the_bound_it_can_prove(Bound left, Bound right, Bound? expected) =>
        Assert.Equal(expected, new Estimate(5, left).Minus(new(3, right))?.Bound);

    private static string? Plain(string? text) => text?.Replace('\u202f', ' ').Replace('\u00a0', ' ');
}
