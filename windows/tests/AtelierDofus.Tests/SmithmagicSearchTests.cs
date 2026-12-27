using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Tests;

public sealed class SmithmagicSearchTests : IDisposable
{
    private const int Amulet = 1;
    private const int RingType = 9;
    private const int BeltType = 10;

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private readonly FakeDofusDb dofusDb = new((7, "anneau brule", "Anneau Brûlé"), (8, "anneau brise", "Anneau Brisé"), (9, "collier", "Collier"), (10, "ceinture", "Ceinture"));

    public SmithmagicSearchTests()
    {
        var strength = GameData.FindRune("Rune Fo")!;
        foreach (var (id, type, jet) in new[] { (7, RingType, 40), (8, RingType, 60), (9, Amulet, 20), (10, BeltType, 90) })
        {
            dofusDb.Types[id] = type;
            dofusDb.Effects[id] = [new(strength.EffectId!.Value, 1, jet, strength.Characteristic!.Value)];
        }
        database = data.Open();
        prices = new(database);
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public async Task Ranks_the_items_of_a_job_and_follows_prices()
    {
        var page = Page();
        Choose(page, "fo");
        page.Job = SmithmagicJob.All[1];
        await page.SearchCommand.ExecuteAsync(null);
        Assert.Equal(["Anneau Brisé", "Anneau Brûlé", "Collier"], page.Shown.Select(offer => offer.Item.Name));
        Assert.Equal(("3 / 3", "3 items compatibles pour Rune Fo."), (page.CandidatesText, page.Status));

        page.Order = SmithmagicColumns.Cost;
        page.Shown[1].Price = 500;
        Assert.Equal(("Anneau Brûlé", "Hors coût runes"), (page.Shown[0].Item.Name, page.Shown[0].CostNote));
        prices.Set(page.Rune.Id, 10);
        Assert.Equal(("10 k", "900 k total"), (page.RuneCostText, page.Shown[0].CostNote));
        page.SearchText = "collier";
        Assert.Equal("1 / 3", page.CandidatesText);
    }

    [Fact]
    public async Task Changing_the_rune_needs_no_new_search()
    {
        var page = Page();
        page.Job = SmithmagicJob.All[1];
        await page.SearchCommand.ExecuteAsync(null);
        Assert.Equal("Aucun item compatible avec Rune Pa So dans ce métier : change de rune ou de métier.", page.EmptyMessage);
        Choose(page, "fo");
        Assert.Equal(3, page.Shown.Count);

        page.Job = SmithmagicJob.All[2];
        Assert.Empty(page.Shown);
        Assert.Equal("Relance une recherche avec les nouveaux critères.", page.Status);
    }

    [Fact]
    public async Task Downloads_each_type_once_per_game_version()
    {
        await Search();
        var first = dofusDb.Requests;
        await Search();
        Assert.Equal(2, dofusDb.Requests - first);

        dofusDb.IsOffline = true;
        Assert.Equal(3, (await Search()).Shown.Count);

        dofusDb.IsOffline = false;
        dofusDb.GameVersion = "3.9";
        var before = dofusDb.Requests;
        await Search();
        Assert.Equal(4, dofusDb.Requests - before);
    }

    [Fact]
    public async Task Says_when_the_items_cannot_be_downloaded()
    {
        dofusDb.IsOffline = true;
        var page = await Search();
        Assert.Equal(("DofusDB ne répond pas : réessaie dans un instant.", "Réessayer"), (page.EmptyMessage, page.EmptyAction));
        dofusDb.IsOffline = false;
        await page.SearchCommand.ExecuteAsync(null);
        Assert.Equal(3, page.Shown.Count);
    }

    [Fact]
    public void Keeps_the_rune_when_the_search_is_left_without_a_choice()
    {
        var page = Page();
        page.RunePicker.Browse();
        Assert.Equal(GameData.DenseRunes.Count, page.RunePicker.Suggestions.Count);
        page.RunePicker.PickHighlightedOrFirstCommand.Execute(null);
        Assert.Equal("Rune Pa So", page.Rune.Name);
        page.RunePicker.Text = "vita";
        page.RunePicker.Leave();
        Assert.Equal(("Rune Pa So", "Rune Pa So"), (page.Rune.Name, page.RunePicker.Text));
    }

    [Fact]
    public async Task Each_sort_choice_is_a_column_and_follows_its_heading()
    {
        var page = await Search();
        Assert.Equal((SmithmagicColumns.Runes, true), (page.SortedBy, page.IsDescending));
        page.SortBy(SmithmagicColumns.Runes);
        Assert.Equal(["Collier", "Anneau Brûlé", "Anneau Brisé"], Names(page));

        foreach (var column in page.Orders)
        {
            page.SortBy(column);
            Assert.Equal((column, column), (page.Order, page.SortedBy));
        }
        page.Order = SmithmagicColumns.Item;
        Assert.Equal(["Anneau Brisé", "Anneau Brûlé", "Collier"], Names(page));
        page.SortBy(SmithmagicColumns.Item);
        Assert.Equal(["Collier", "Anneau Brûlé", "Anneau Brisé"], Names(page));
    }

    [Theory]
    [InlineData(SmithmagicColumns.Cost)]
    [InlineData(SmithmagicColumns.Price)]
    public async Task Items_without_a_price_stay_last_both_ways(string column)
    {
        var page = await Search();
        prices.Set(7, 5_000);
        prices.Set(9, 100);
        page.SortBy(column);
        Assert.Equal(["Collier", "Anneau Brûlé", "Anneau Brisé"], Names(page));
        page.SortBy(column);
        Assert.Equal(["Anneau Brûlé", "Collier", "Anneau Brisé"], Names(page));
    }

    [Theory]
    [InlineData(SmithmagicColumns.Runes, SmithmagicOrder.Potential)]
    [InlineData(SmithmagicColumns.Cost, SmithmagicOrder.Cost)]
    [InlineData(SmithmagicColumns.Level, SmithmagicOrder.Level)]
    [InlineData(SmithmagicColumns.Item, SmithmagicOrder.Name)]
    public void Columns_first_sort_as_the_site_does(string column, SmithmagicOrder order)
    {
        var random = new Random(3);
        string[] words = ["Épée", "epee", "Anneau d’Or", "Anneau 2", "Anneau 10", "Cape-Bleue", "cape bleue", "Œil"];
        List<SmithmagicCandidate> candidates = [.. Enumerable.Range(1, 300).Select(id => new SmithmagicCandidate(new(id, words[random.Next(words.Length)], random.Next(1, 9)), "Anneau", 1, 9, random.Next(1, 9), random.Next(1, 9)))];
        long? Price(long id) => id % 3 == 0 ? null : id % 7 * 100;
        IReadOnlyList<SmithmagicOffer> Site(SmithmagicOrder wanted) => SmithmagicOffer.Search(candidates, new(), wanted, 5, Price);
        Assert.Equal(Site(order), SmithmagicColumns.Sort(Site(SmithmagicOrder.Potential), column, SmithmagicColumns.StartsWithTheHighest(column)));
    }

    [Fact]
    public async Task Says_which_prices_are_missing_to_compare_costs()
    {
        var page = await Search();
        Assert.Equal(("Il manque le prix de 3 items pour comparer les coûts.", "Anneau Brisé"), (page.MissingText, page.FirstUnpriced?.Item.Name));
        Assert.Equal(("Rune Fo", "Prix manquant"), (page.UnpricedRune?.Name, page.RuneCostText));
        foreach (var id in new[] { 7, 8, 9, page.Rune.Id }) prices.Set(id, 100);
        Assert.Equal((null, null, null), (page.MissingText, page.FirstUnpriced, page.UnpricedRune));
    }

    private static IEnumerable<string> Names(SmithmagicSearchViewModel page) => page.Shown.Select(offer => offer.Item.Name);

    private async Task<SmithmagicSearchViewModel> Search()
    {
        var page = Page();
        Choose(page, "fo");
        page.Job = SmithmagicJob.All[1];
        await page.SearchCommand.ExecuteAsync(null);
        return page;
    }

    private static void Choose(SmithmagicSearchViewModel page, string name) => page.RunePicker.PickCommand.Execute(GameData.FindRune(name)!.ToItem());

    private SmithmagicSearchViewModel Page() => new(new(dofusDb.Client(), data.Directory.EquipmentFolder), prices, new(prices, new KnownItemStore(database)));
}
