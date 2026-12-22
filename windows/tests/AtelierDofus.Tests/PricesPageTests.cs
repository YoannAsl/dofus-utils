using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Tests;

public sealed class PricesPageTests : IDisposable
{
    private static readonly GameItem Wheat = new(289, "Blé", 1, TypeId: 34, TypeName: "Céréale");

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private readonly KnownItemStore knownItems;
    private readonly PricesViewModel page;

    public PricesPageTests()
    {
        database = data.Open();
        prices = new(database);
        knownItems = new(database);
        knownItems.Remember([Wheat]);
        var log = new TradeLog(database, prices);
        page = new(new FakeDofusDb((289, "ble", "Blé")).Client(), prices, knownItems, new(database, prices, log), new(database), new());
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void Shows_when_a_price_was_seen()
    {
        prices.SetAsSeen(289, 10, DateTimeOffset.UtcNow.AddHours(-2.5));
        var row = Assert.Single(page.Rows);
        Assert.Equal(("il y a 2 h", true), (row.SeenText, row.IsRecent));

        prices.Restore(289, (10, DateTimeOffset.UtcNow.AddDays(-9)));
        Assert.Equal(("il y a 9 j", false), (row.SeenText, row.IsRecent));

        prices.Restore(289, (10, DateTimeOffset.UnixEpoch));
        Assert.Equal(("–", null), (row.SeenText, row.SeenHint));
    }

    [Fact]
    public async Task A_search_without_saved_price_goes_on_in_the_whole_catalogue()
    {
        prices.Set(289, 10);
        page.SearchText = "zzz";
        await WaitFor(() => page.CanSearchCatalog);

        page.SearchCatalogCommand.Execute(null);
        Assert.Equal(("zzz", "Tout le catalogue", false), (page.SearchText, page.Category.Label, page.CanSearchCatalog));
    }

    [Theory]
    [InlineData(0.5, "à l’instant")]
    [InlineData(59, "il y a 59 min")]
    [InlineData(60 * 23, "il y a 23 h")]
    [InlineData(60 * 24 * 59, "il y a 59 j")]
    [InlineData(60 * 24 * 90, "il y a 3 mois")]
    [InlineData(60 * 24 * 800, "il y a 2 ans")]
    public void Says_an_age_in_its_largest_unit(double minutes, string text) => Assert.Equal(text, French.Ago(TimeSpan.FromMinutes(minutes)));

    private static async Task WaitFor(Func<bool> isTrue)
    {
        for (var attempt = 0; attempt < 100 && !isTrue(); attempt++) await Task.Delay(20);
        Assert.True(isTrue());
    }
}
