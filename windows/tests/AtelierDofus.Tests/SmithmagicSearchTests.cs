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
        Assert.Equal(["Anneau Brisé", "Anneau Brûlé", "Collier"], page.Offers.Select(offer => offer.Item.Name));
        Assert.Equal(("3 / 3", "3 items compatibles pour Rune Fo."), (page.CandidatesText, page.Status));

        page.Order = page.Orders[1];
        page.Offers[1].Price = 500;
        Assert.Equal(("Anneau Brûlé", "Hors coût runes"), (page.Offers[0].Item.Name, page.Offers[0].CostNote));
        prices.Set(page.Rune.Id, 10);
        Assert.Equal(("10 k", "900 k total"), (page.RuneCostText, page.Offers[0].CostNote));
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
        Assert.Equal(3, page.Offers.Count);

        page.Job = SmithmagicJob.All[2];
        Assert.Empty(page.Offers);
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
        Assert.Equal(3, (await Search()).Offers.Count);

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
        Assert.Equal(3, page.Offers.Count);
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
