using AtelierDofus.App.Capture;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class ItemLinkTests : IDisposable
{
    private static readonly GameItem Ring = new(7, "Anneau Brûlé", 60);
    private static readonly GameItem Wood = new(300, "Bois de Frêne", 1);

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PricesViewModel prices;
    private readonly ShellViewModel shell;

    public ItemLinkTests()
    {
        var client = new FakeDofusDb((7, "anneau brule", "Anneau Brûlé"), (300, "bois de frene", "Bois de Frêne")) { Recipes = { [7] = [(300, 2)] } }.Client();
        database = data.Open();
        var store = new PriceStore(database);
        var log = new TradeLog(database, store);
        var settings = new SettingsStore(database);
        settings.Write("surveillance-hdv", "False");
        settings.Write("suivi-chasses", "False");
        prices = new(client, store, new(database), new(database, store, log), new(database), new(), log, (_, _) => { }, (_, _) => { });
        var matcher = new MarketItemMatcher(client, new ItemCatalogue(client, data.Directory.CatalogueFile));
        var reviews = new ReviewsViewModel(new(store, new(database), matcher, new(database, new App.Platform.PngFiles())), matcher, new());
        shell = new([new("Prix", "", prices), new("Liste de craft", "", new object())], reviews, new(), settings, new AuctionWatchService(new WrittenText(), () => null, (_, _) => Task.CompletedTask));
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void An_item_without_saved_price_opens_and_leads_back()
    {
        var left = shell.Current = shell.Sections[1];
        var cameBack = 0;
        shell.CameBack += () => cameBack++;

        shell.OpenItemCommand.Execute(Ring);
        Assert.Equal(("Prix", "Anneau Brûlé", "Retour à « Liste de craft »"), (shell.Current.Label, prices.Detail?.Item.Name, prices.BackText));

        prices.GoBackCommand.Execute(null);
        Assert.Equal((left, null, null, 1), (shell.Current, prices.Detail, prices.BackText, cameBack));
    }

    [Fact]
    public void An_ingredient_leads_back_to_its_item_then_to_the_page()
    {
        var left = shell.Current = shell.Sections[1];
        shell.OpenItemCommand.Execute(Ring);
        shell.OpenItemCommand.Execute(Wood);
        Assert.Equal(("Bois de Frêne", "Retour à « Anneau Brûlé »"), (prices.Detail?.Item.Name, prices.BackText));

        prices.GoBackCommand.Execute(null);
        Assert.Equal(("Prix", "Anneau Brûlé", "Retour à « Liste de craft »"), (shell.Current.Label, prices.Detail?.Item.Name, prices.BackText));
        prices.GoBackCommand.Execute(null);
        Assert.Same(left, shell.Current);
    }

    [Fact]
    public void A_name_of_the_prices_leads_back_only_to_another_detail()
    {
        shell.Current = shell.Sections[0];
        shell.OpenItemCommand.Execute(Ring);
        Assert.Equal(("Anneau Brûlé", null), (prices.Detail?.Item.Name, prices.BackText));

        shell.OpenItemCommand.Execute(Wood);
        Assert.Equal("Retour à « Anneau Brûlé »", prices.BackText);
        prices.GoBackCommand.Execute(null);
        Assert.Equal(("Anneau Brûlé", null), (prices.Detail?.Item.Name, prices.BackText));
    }

    [Fact]
    public void The_hunt_flag_says_whether_hunts_are_followed()
    {
        Assert.Equal("Suivre les chasses au trésor : désactivé", shell.HuntText);
        shell.IsFollowingHunts = true;
        Assert.StartsWith("Suivre les chasses au trésor : activé", shell.HuntText);
        shell.IsFollowingHunts = false;
    }

    [Fact]
    public void Closing_the_detail_stays_on_the_prices()
    {
        shell.Current = shell.Sections[1];
        shell.OpenItemCommand.Execute(Ring);
        prices.CloseDetailCommand.Execute(null);
        Assert.Equal(("Prix", null, null), (shell.Current.Label, prices.Detail, prices.BackText));
    }
}
