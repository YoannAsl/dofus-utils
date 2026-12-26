using System.Windows.Controls;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class CraftListTests : IDisposable
{
    private static readonly GameItem Ring = new(7, "Anneau Brûlé", 60, HasRecipe: true);
    private static readonly GameItem Hat = new(8, "Chapeau Brisé", 50, HasRecipe: true);

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private readonly CraftListStore store;
    private readonly Notifications notifications = new();
    private readonly FakeDofusDb dofusDb = new();
    private readonly CraftListViewModel page;

    public CraftListTests()
    {
        dofusDb.Recipes[7] = [(300, 2), (301, 1)];
        dofusDb.Recipes[8] = [(301, 4)];
        database = data.Open();
        prices = new(database);
        store = new(database);
        var client = dofusDb.Client();
        page = new(store, prices, new PriceBook(prices, new KnownItemStore(database)), client, new(client, new ItemCatalogue(client, data.Directory.CatalogueFile)), notifications);
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void A_page_shown_again_keeps_its_tab() => AppThread.Run(() =>
    {
        var left = new CraftListPage { DataContext = page };
        AppThread.LetBindingsUpdate();
        Assert.Equal((true, false), Tabs(left));
        ((RadioButton)left.FindName("ShowsShopping")).IsChecked = true;

        var shown = new CraftListPage { DataContext = page };
        AppThread.LetBindingsUpdate();
        Assert.Equal((false, true), Tabs(shown));

        ((RadioButton)shown.FindName("ShowsCrafts")).IsChecked = true;
        Assert.Equal((true, false), Tabs(shown));

        static (bool?, bool?) Tabs(CraftListPage page) => (((RadioButton)page.FindName("ShowsCrafts")).IsChecked, ((RadioButton)page.FindName("ShowsShopping")).IsChecked);
    });

    [Fact]
    public void Counts_the_recipes_once_there_are_some()
    {
        Assert.Equal("", page.RecipesNote);
        Add(Ring, Ring, Hat);
        Assert.Equal("2 recettes", page.RecipesNote);
    }

    [Fact]
    public void Adds_up_ingredients_shared_by_several_items()
    {
        Add(Ring, Ring, Hat);
        Assert.Equal(["2", "1"], page.Lines.Select(line => line.QuantityText));
        Assert.Equal([(300, "4"), (301, "6")], page.Shopping.Select(line => (line.Item.Id, line.QuantityText)));
        Assert.Equal("–", page.TotalText);
        Assert.StartsWith("2 prix manquants : ", page.MissingText);

        page.Shopping[0].Price = 10;
        Assert.Equal(("≥ 40 k", "≥ 20 k", "1 prix manquant"), (page.TotalText, page.Lines[0].UnitCostText, page.Lines[0].MissingText));
        page.Shopping[1].Price = 5;
        Assert.Equal(("70 k", "50 k", "Prix manquant"), (page.TotalText, page.Lines[0].SubtotalText, new ShoppingLineViewModel(new(Ring, 1, null), null!).SubtotalText));
    }

    [Fact]
    public void Missing_prices_come_first_and_stay_in_place_while_they_are_filled_in()
    {
        prices.Set(300, 10);
        Add(Ring);
        Assert.Equal([300, 301], page.Shopping.Select(line => line.Item.Id));

        page.ShowMissingPrices();
        Assert.Equal((CraftListTab.Shopping, 301), (page.Tab, page.FirstUnpriced?.Item.Id));
        Assert.Equal([301, 300], page.Shopping.Select(line => line.Item.Id));

        page.Shopping[0].Price = 5;
        Assert.Equal([301, 300], page.Shopping.Select(line => line.Item.Id));
        Assert.Equal((null, null), (page.MissingText, page.FirstUnpriced));

        page.Tab = CraftListTab.Crafts;
        Assert.Equal([300, 301], page.Shopping.Select(line => line.Item.Id));
    }

    [Fact]
    public void Shows_only_the_chosen_groups_and_adds_into_the_only_one()
    {
        Add(Ring, Hat);
        page.Lines[0].Group = "  Mode  du jour ";
        Assert.Equal(["Tous", "Mode du jour", "Sans groupe"], page.Filters.Select(filter => filter.Label));

        page.Filters[1].IsSelected = true;
        Add(Hat);
        Assert.Equal(["Anneau Brûlé", "Chapeau Brisé"], page.Lines.Select(line => line.Name));
        Assert.All(page.Lines, line => Assert.Equal("Mode du jour", line.Group));
        Assert.Equal("Vider ce groupe", page.ClearText);

        page.ClearCommand.Execute(null);
        Assert.Equal(CraftEntry.NoGroup, Assert.Single(store.Entries).Group);
        notifications.UndoCommand.Execute(null);
        Assert.Equal(3, store.Entries.Count);
    }

    [Fact]
    public void Keeps_the_quantity_when_the_typed_one_is_not_valid()
    {
        Add(Ring);
        page.Lines[0].QuantityText = "12";
        page.Lines[0].QuantityText = "";
        Assert.Equal(12, store.Entries[0].Quantity);
        page.Lines[0].RestoreQuantityCommand.Execute(null);
        Assert.Equal("12", page.Lines[0].QuantityText);

        page.Lines[0].SplitOneCommand.Execute(null);
        Assert.Equal(["11", "1"], page.Lines.Select(line => line.QuantityText));
    }

    [Fact]
    public void Offers_to_retry_a_recipe_that_could_not_be_read()
    {
        dofusDb.IsOffline = true;
        Add(Ring);
        Assert.Equal((true, "Recettes indisponibles", "Recette indisponible", "–"), (page.HasFailed, page.TotalNote, page.Lines[0].UnitCostText, page.ShoppingText));

        dofusDb.IsOffline = false;
        page.RetryCommand.Execute(null);
        Assert.Equal((false, 2, "2"), (page.HasFailed, page.Shopping.Count, page.ShoppingText));

        dofusDb.IsOffline = true;
        Add(Hat);
        Assert.Equal("≥ 2", page.ShoppingText);
    }

    [Fact]
    public void The_shopping_tab_offers_to_retry_when_no_recipe_could_be_read()
    {
        page.Tab = CraftListTab.Shopping;
        dofusDb.IsOffline = true;
        Add(Ring);
        Assert.Equal((true, "Réessayer"), (page.EmptyMessage is not null, page.EmptyAction));

        dofusDb.IsOffline = false;
        page.RetryCommand.Execute(null);
        Assert.Equal((null, null), (page.EmptyMessage, page.EmptyAction));
    }

    private void Add(params GameItem[] items)
    {
        foreach (var item in items) page.Picker.PickCommand.Execute(item);
    }
}
