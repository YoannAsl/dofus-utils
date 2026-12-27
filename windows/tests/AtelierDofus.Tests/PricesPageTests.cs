using System.IO;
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
    private readonly FakeDofusDb dofusDb = new((289, "ble", "Blé"));
    private readonly Notifications notifications = new();
    private readonly PricesViewModel page;

    public PricesPageTests()
    {
        database = data.Open();
        prices = new(database);
        knownItems = new(database);
        knownItems.Remember([Wheat]);
        var log = new TradeLog(database, prices);
        page = new(dofusDb.Client(), prices, knownItems, new(database, prices, log), new(database), notifications, log, (_, _) => { }, (_, _) => { });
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

    [Fact]
    public async Task A_search_with_saved_prices_can_go_on_to_the_items_without_one()
    {
        prices.Set(289, 10);
        Assert.False(page.CanSearchCatalog);

        page.SearchText = "blé";
        await WaitFor(() => page.CanSearchCatalog);
        Assert.Single(page.Rows);
    }

    [Fact]
    public async Task Offline_another_category_does_not_keep_the_rows_of_the_previous_one()
    {
        prices.Set(289, 10);
        Assert.Single(page.Rows);

        dofusDb.IsOffline = true;
        page.Category = page.Categories.Single(category => category.Label == "Équipements");
        await WaitFor(() => page.HasFailed);
        Assert.Empty(page.Rows);
        Assert.Equal(("DofusDB ne répond pas : réessaie dans un instant.", "Réessayer"), (page.EmptyMessage, page.EmptyAction));

        page.Category = page.Categories[0];
        await WaitFor(() => page.Rows.Count == 1);
        Assert.Null(page.EmptyMessage);
    }

    [Fact]
    public async Task The_type_is_offered_only_where_it_can_be_used()
    {
        dofusDb.TypeNames[34] = "Céréale";
        Assert.Equal((false, "Chercher dans tes prix"), (page.CanFilterByType, page.Category.SearchHint));

        page.Category = page.Categories.Single(category => category.Label == "Ressources et runes");
        await WaitFor(() => page.CanFilterByType);
        page.Category = page.Categories[0];
        Assert.False(page.CanFilterByType);
    }

    [Fact]
    public async Task Without_any_price_it_leads_to_the_catalogue()
    {
        page.SearchText = "blé";
        await WaitFor(() => page.Status == "0 prix enregistrés");
        Assert.Equal(("Chercher dans le catalogue", false), (page.EmptyAction, page.CanSearchCatalog));
        page.EmptyCommand.Execute(null);
        Assert.Equal("Tout le catalogue", page.Category.Label);
        await WaitFor(() => page.Rows.Count == 1);
        Assert.Null(page.EmptyAction);
    }

    [Fact]
    public async Task Items_priced_from_the_game_show_their_type_with_one_request_in_all()
    {
        dofusDb.TypeNames[33] = "Pain";
        knownItems.Remember([new(500, "Pain au Blé", 10, TypeId: 33), new(501, "Pain aux Noix", 20, TypeId: 33)]);
        prices.Set(289, 10);
        Assert.Equal(0, dofusDb.TypeRequests);

        prices.Set(500, 10);
        await WaitFor(() => page.Rows.Any(row => row.TypeName == "Pain"));
        prices.Set(501, 10);
        await WaitFor(() => page.Rows.Count(row => row.TypeName == "Pain") == 2);
        Assert.Equal(1, dofusDb.TypeRequests);
    }

    [Fact]
    public void Offline_the_saved_prices_stay_and_the_types_are_asked_for_once()
    {
        dofusDb.IsOffline = true;
        knownItems.Remember([new(500, "Pain au Blé", 10, TypeId: 33), new(501, "Pain aux Noix", 20, TypeId: 33)]);
        prices.Set(500, 10);
        prices.Set(501, 10);

        Assert.Equal(["–", "–"], page.Rows.Select(row => row.TypeName));
        Assert.Equal((false, 1), (page.HasFailed, dofusDb.TypeRequests));
    }

    [Theory]
    [InlineData("""{"prices":{"1519":10}}""", "Import terminé : 1 prix ajouté, 0 brisages, 0 coefficients, 0 opérations de suivi.")]
    [InlineData("""{"prices":{"1519":10},"itemPrices":{"289":5},"brisageCoefficients":{"44":80}}""", "Import terminé : 1 prix ajouté (1 déjà enregistré), 0 brisages, 1 coefficient, 0 opérations de suivi.")]
    [InlineData("""{"itemPrices":{"289":5,"44":6}}""", "Import terminé : 0 prix ajoutés (2 déjà enregistrés), 0 brisages, 0 coefficients, 0 opérations de suivi.")]
    public void Says_what_an_import_added_and_what_it_left_alone(string export, string text)
    {
        prices.Set(289, 10);
        if (!export.Contains("1519")) prices.Set(44, 10);
        var file = Path.Combine(data.Directory.Path, "export.json");
        File.WriteAllText(file, export);

        page.Import(file);

        Assert.Equal((text, 10), (notifications.Message, prices.Get(289)));
    }

    [Theory]
    [InlineData("""{"prices":{"1519":10}}""", "Export terminé : 1 prix, 0 brisages, 0 coefficients, 0 opérations de suivi.")]
    [InlineData("""{"prices":{"1519":10},"itemPrices":{"289":5},"brisageCoefficients":{"44":80}}""", "Export terminé : 2 prix, 0 brisages, 1 coefficient, 0 opérations de suivi.")]
    public void Says_everything_an_export_holds(string saved, string text)
    {
        var file = Path.Combine(data.Directory.Path, "export.json");
        File.WriteAllText(file, saved);
        page.Import(file);

        page.Export(file);

        Assert.Equal(text, notifications.Message);
        Assert.Equal(prices.All, WebBackupReader.Read(File.ReadAllText(file)).Prices);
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
