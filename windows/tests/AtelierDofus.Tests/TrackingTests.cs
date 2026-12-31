using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using AtelierDofus.App.Capture;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Smithmagic;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Tests;

public sealed class TrackingTests : IDisposable
{
    private const int VitalityRune = 1523;
    private const int StrengthRune = 1519;

    private static readonly GameItem Ring = new(7, "Anneau Brûlé", 60, HasRecipe: true, IconUrl: DofusDbClient.IconUrl(70));

    private readonly TemporaryData data = new();
    private readonly ManualClock clock = new(new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private readonly PriceBook book;
    private readonly TradeLog log;
    private readonly SmithmagicSessionStore sessions;
    private readonly GameSaleStore sales;
    private readonly GameHistoryStore history;
    private readonly FakeDofusDb catalogue = new((7, "anneau brule", "Anneau Brûlé"));
    private readonly DofusDbClient dofusDb;
    private readonly Notifications notifications = new();
    private readonly RecorderViewModel recorder;
    private readonly TrackingViewModel page;

    public TrackingTests()
    {
        dofusDb = catalogue.Client();
        database = data.Open(clock);
        prices = new(database, clock);
        log = new(database, prices);
        sessions = new(database, log);
        book = new(prices, new KnownItemStore(database));
        var items = new ItemSuggestions(dofusDb, new ItemCatalogue(dofusDb, data.Directory.CatalogueFile));
        var costs = new CraftCosts(dofusDb, book);
        recorder = new(sessions, new SmithmagicRecorder(sessions, log, dofusDb, clock), book, items, notifications, _ => new NoForgeWatch());
        page = new(log, prices, book, sales = new(database, log), history = new(database), notifications, new(log, book, costs, items, _ => { }, notifications, clock), new(log, book, costs, items, notifications, clock), recorder);
    }

    public void Dispose()
    {
        recorder.Dispose();
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void A_page_shown_again_keeps_its_tab() => AppThread.Run(() =>
    {
        var left = new TrackingPage { DataContext = page };
        AppThread.LetBindingsUpdate();
        Assert.Equal((true, false), Tabs(left));
        ((RadioButton)left.FindName("ShowsHistory")).IsChecked = true;

        var shown = new TrackingPage { DataContext = page };
        AppThread.LetBindingsUpdate();
        Assert.Equal((false, true), Tabs(shown));

        ((RadioButton)shown.FindName("ShowsLedgers")).IsChecked = true;
        Assert.Equal((true, false), Tabs(shown));

        static (bool?, bool?) Tabs(TrackingPage page) => (((RadioButton)page.FindName("ShowsLedgers")).IsChecked, ((RadioButton)page.FindName("ShowsHistory")).IsChecked);
    });

    [Fact]
    public void Saves_a_craft_then_a_sale_and_shows_what_they_brought()
    {
        page.Trade.Start(TradeKind.Craft, Ring, 2);
        page.Trade.Amount = "1 000";
        page.Trade.SubmitCommand.Execute(null);
        clock.Advance(TimeSpan.FromHours(1));
        page.NoteSaleCommand.Execute(Assert.Single(page.Ledgers.Shown));
        page.Trade.Amount = "3000";
        page.Trade.UseTaxCommand.Execute(null);
        page.Trade.SubmitCommand.Execute(null);

        var row = Assert.Single(page.Ledgers.Shown);
        Assert.Equal((2, 2, 0, 1940.0), (row.Crafted, row.Sold, row.Stock, row.Balance));
        Assert.Equal(["Vente", "Craft"], page.History.Shown.Select(entry => entry.KindLabel));
        Assert.Equal((70L, 60L), (log.Trades[0].IconId, log.Trades[0].Level));
    }

    [Fact]
    public void A_shatter_with_an_unpriced_rune_shows_a_lower_bound()
    {
        prices.Set(VitalityRune, 10);
        page.NoteShatter(Ring, 1, 100, null, [(GameData.SmithmagicRune(VitalityRune)!, 5), (GameData.SmithmagicRune(StrengthRune)!, 2)]);
        Assert.Equal("Coût 100 k · Runes ≥ 50 k (1 prix manquant) · Bénéfice ≥ -50 k", page.Shatter.ResultText);

        prices.Set(StrengthRune, 20);
        Assert.Equal("Coût 100 k · Runes 90 k · Bénéfice -10 k", page.Shatter.ResultText);
    }

    [Fact]
    public void Every_figure_that_depends_on_a_missing_price_is_a_lower_bound_without_a_colour() => AppThread.Run(() =>
    {
        log.Save(ACraft("a", 100) with { Quantity = 3 });
        log.Save(new Shatter("b", "2026-12-01T10:00:00.000Z", 7, "Anneau Brûlé", 70, 60, 2, 100, null, [new(VitalityRune, 50, 10), new(StrengthRune, 2, null)]));
        log.Save(ACraft("c", 40) with { ItemId = 8, ItemName = "Anneau Perdu" });
        prices.Set(8, 60);
        var shown = new TrackingPage { DataContext = page };
        using var window = new HwndSource(new HwndSourceParameters("test", 1400, 900) { WindowStyle = 0 }) { RootVisual = shown };
        AppThread.LetBindingsUpdate();

        Assert.Equal(("≥ 500 k", "≥ 60 k", "Runes ≥ 500 k · 1 prix manquant"), (Plain(page.IncomeText), Plain(page.StockValueText), Plain(page.IncomeNote)));
        Assert.Contains("Encaissé : runes ≥ 500 k · 1 prix manquant", Plain(page.Ledgers.Shown.Single(row => row.RuneMissing > 0).DetailsText));
        Assert.Equal(["-40 k", "–", "≥ +360 k", "≥ +400 k", "≥ +433 k"], Gains().Select(gain => Plain(gain.Text)).Order(StringComparer.Ordinal).OrderBy(text => text.Contains('≥')));
        Assert.All(Gains().Where(gain => gain.Text.Contains('≥')), gain => Assert.Equal(DependencyProperty.UnsetValue, gain.ReadLocalValue(TextBlock.ForegroundProperty)));

        page.Tab = TrackingTab.History;
        AppThread.LetBindingsUpdate();
        var shatter = page.History.Shown.Single(row => row.Kind == EntryKind.Shatter);
        Assert.Equal("≥ 250 k", Plain(shatter.UnitText));
        Assert.Contains("≥ +500 k", Gains().Select(gain => Plain(gain.Text)));

        prices.Set(StrengthRune, 10);
        Assert.Equal(("520 k", "≥ 60 k"), (Plain(page.IncomeText), Plain(page.StockValueText)));

        List<GainText> Gains() => [.. VisualSearch.AllIn<GainText>(shown).Where(gain => gain.IsVisible)];

        static string Plain(string text) => text.Replace('\u202f', ' ');
    });

    [Fact]
    public void A_sale_noted_from_elsewhere_is_ready_to_save()
    {
        page.NoteSale(Ring, 1, 12_000);
        Assert.Equal((EntryKind.Sale, "1", French.Number(12_000)), (page.Kind, page.Trade.Quantity, page.Trade.Amount));
        page.Trade.SubmitCommand.Execute(null);
        Assert.Equal((TradeKind.Sale, 7L, 12_000L), Assert.Single(log.Trades) is var sale ? (sale.Kind, sale.ItemId, sale.Amount) : default);

        page.NoteSale(Ring, 1);
        Assert.Equal("", page.Trade.Amount);
    }

    [Fact]
    public void Game_sales_show_at_once_and_the_batch_can_be_undone()
    {
        log.Save(ACraft("a", 500));
        var match = sales.Handle([Seen("2026-12-01T09:00", 3000)], showsWholeList: true);
        Assert.Equal(("1 vente ajoutée", "Anneau Brûlé, 3\u202f000 k"), (match.Heading(), match.Details(unread: 0)));
        Assert.Equal((1, 0, 2440.0), Assert.Single(page.Ledgers.Shown) is var row ? (row.Sold, row.Stock, row.Balance) : default);
        Assert.Equal(["Vente", "Craft"], page.History.Shown.Select(entry => entry.KindLabel));

        Assert.Equal("Lue dans le jeu · 09:00", page.History.Shown[0].Note);

        sales.TakeBack(match.Added);
        Assert.Equal("Craft", Assert.Single(page.History.Shown).KindLabel);
        Assert.Empty(sales.Handle([Seen("2026-12-01T09:00", 3000)], showsWholeList: true).Sales);
        sales.PutBack(match);
        Assert.Equal(["Vente", "Craft"], page.History.Shown.Select(entry => entry.KindLabel));
        Assert.Empty(sales.Handle([Seen("2026-12-01T09:00", 3000)], showsWholeList: true).Sales);
    }

    [Fact]
    public void A_sale_already_noted_says_so_and_can_be_added_as_another_one()
    {
        log.Save(ACraft("a", 500));
        page.NoteSale(Ring, 1, 3000);
        page.Trade.SubmitCommand.Execute(null);
        var match = sales.Handle([Seen("2026-12-01T09:00", 3000)], showsWholeList: true);
        Assert.Equal("1 vente déjà notée", match.Heading());

        var noted = page.History.Shown[0];
        Assert.Equal((true, "Déjà notée · 01/12 à 09:00"), (noted.WasAlreadyNoted, noted.Note));
        page.AddAnotherCommand.Execute(noted);
        Assert.Equal((2, false), (log.Trades.Count(trade => trade.Kind == TradeKind.Sale), page.History.Shown.Any(row => row.WasAlreadyNoted)));

        notifications.UndoCommand.Execute(null);
        Assert.Equal((1, true), (log.Trades.Count(trade => trade.Kind == TradeKind.Sale), page.History.Shown[0].WasAlreadyNoted));
    }

    [Fact]
    public void Sales_without_stock_can_be_added_or_ignored()
    {
        log.Save(ACraft("a", 500));
        var match = sales.Handle([Seen("2026-12-01T08:00", 3000), Seen("2026-12-01T09:00", 4000), Seen("2026-12-01T10:00", 5000)], showsWholeList: true);
        Assert.Equal(("1 vente ajoutée", "Anneau Brûlé, 3\u202f000 k · 2 à vérifier dans le suivi"), (match.Heading(), match.Details(unread: 0)));
        Assert.Equal((2, "2 ventes à vérifier : pas assez de crafts disponibles à la date de la vente", "01/12 à 10:00 · 5\u202f000 k"), (page.WaitingSales.Count, page.WaitingSalesTitle, page.WaitingSales[0].Text));

        page.AddWaitingCommand.Execute(page.WaitingSales[0]);
        Assert.Equal((1, 2), (page.WaitingSales.Count, log.Trades.Count(trade => trade.Kind == TradeKind.Sale)));
        page.IgnoreAllWaitingCommand.Execute(null);
        Assert.False(page.HasWaitingSales);
        notifications.UndoCommand.Execute(null);
        Assert.Single(page.WaitingSales);
        page.IgnoreWaitingCommand.Execute(page.WaitingSales[0]);

        Assert.Empty(sales.Handle([Seen("2026-12-01T09:00", 4000), Seen("2026-12-01T10:00", 5000)], showsWholeList: true).Sales);
    }

    [Fact]
    public void The_sales_to_check_stay_open_until_none_is_left_and_the_next_ones_come_folded()
    {
        sales.Handle([Seen("2026-12-01T09:00", 4000), Seen("2026-12-01T10:00", 5000)], showsWholeList: true);
        Assert.Equal((true, false), (page.HasWaitingSales, page.ShowsWaitingSales));
        page.ShowsWaitingSales = true;
        page.AddWaitingCommand.Execute(page.WaitingSales[0]);
        Assert.True(page.ShowsWaitingSales);
        page.IgnoreWaitingCommand.Execute(page.WaitingSales[0]);

        sales.Handle([Seen("2026-12-01T11:00", 6000)], showsWholeList: true);
        Assert.Equal((true, false), (page.HasWaitingSales, page.ShowsWaitingSales));
    }

    [Fact]
    public void Unsold_items_are_grouped_and_compared_with_the_saved_price()
    {
        prices.Set(Ring.Id, 320);
        history.Record([UnsoldLot("2026-12-01T09:00", 3954), UnsoldLot("2026-12-01T09:00", 3954), UnsoldLot("2026-12-01T10:00", 2500)], "0", "9", "Alba");

        Assert.Equal("3 invendus à remettre en vente", page.UnsoldTitle);
        Assert.Equal(
            [
                ("Lot de 10 · 2\u202f500 k le lot, soit 250 k/u · 01/12 à 10:00 · vu sur Alba", "Prix HDV enregistré : 320 k/u", false),
                ("2 lots de 10 · 3\u202f954 k le lot, soit 395 k/u · 01/12 à 09:00 · vu sur Alba", "Plus cher que le prix HDV enregistré : 395 contre 320 k/u", true),
            ],
            page.Unsold.Select(row => (row.Text, row.MarketText, row.IsAboveMarket)));

        prices.Set(Ring.Id, 500);
        Assert.All(page.Unsold, row => Assert.Equal((false, "Prix HDV enregistré : 500 k/u"), (row.IsAboveMarket, row.MarketText)));
        Assert.Empty(log.Trades);
        Assert.Null(page.Balance);
        Assert.False(page.HasWaitingSales);
    }

    [Fact]
    public void Unsold_items_seen_on_two_characters_share_one_row()
    {
        history.Record([UnsoldLot("2026-12-01T09:00", 3954)], "0", "9", "Alba");
        history.Record([UnsoldLot("2026-12-01T09:00", 3954), UnsoldLot("2026-12-01T09:00", 3954)], "0", "9", "Brune");

        Assert.Equal("2 lots de 10 · 3\u202f954 k le lot, soit 395 k/u · 01/12 à 09:00 · vu sur Alba, Brune", Assert.Single(page.Unsold).Text);
    }

    [Fact]
    public void Unsold_items_can_be_put_back_or_ignored_and_brought_back()
    {
        history.Record([UnsoldLot("2026-12-01T09:00", 3954), UnsoldLot("2026-12-01T09:00", 3954), UnsoldLot("2026-12-01T10:00", 2500)], "0", "9", null);
        page.ShowsUnsold = true;

        page.PutBackOnSaleCommand.Execute(page.Unsold[1]);
        Assert.Equal(("1 invendu à remettre en vente", "2 invendus remis en vente · Anneau Brûlé"), (page.UnsoldTitle, notifications.Message));
        notifications.UndoCommand.Execute(null);
        Assert.Equal((2, "3 invendus à remettre en vente"), (page.Unsold.Count, page.UnsoldTitle));

        page.IgnoreUnsoldCommand.Execute(page.Unsold[0]);
        Assert.Equal(2, Assert.Single(page.Unsold).Lots.Count);
        page.IgnoreAllUnsoldCommand.Execute(null);
        Assert.Equal((false, false), (page.HasUnsold, page.ShowsUnsold));
        notifications.UndoCommand.Execute(null);
        Assert.Equal("2 invendus à remettre en vente", page.UnsoldTitle);
    }

    [Fact]
    public void The_unsold_stock_shows_its_value_or_that_it_has_none()
    {
        Assert.Equal(("Aucun", null), (page.StockValueText, page.StockNote));

        log.Save(ACraft("a", 500) with { Quantity = 2 });
        Assert.Equal(("–", "2 objets au prix HDV · 1 prix manquant"), (page.StockValueText, page.StockNote));

        prices.Set(Ring.Id, 700);
        Assert.Equal((-500.0, "≈ 1\u202f400 k", "2 objets au prix HDV"), (page.Balance, page.StockValueText, page.StockNote));
    }

    [Fact]
    public void The_form_says_whether_it_notes_or_edits()
    {
        log.Save(ACraft("a", 500));
        page.NoteCraftCommand.Execute(page.Ledgers.Shown[0]);
        Assert.Equal("Noter un craft", page.FormTitle);
        page.EditCommand.Execute(page.History.Shown[0]);
        Assert.Equal("Modifier le craft", page.FormTitle);
        page.Trade.ClearCommand.Execute(null);
        Assert.Equal("Noter un craft", page.FormTitle);
    }

    [Fact]
    public void Closing_the_form_keeps_what_was_typed()
    {
        page.NoteSale(Ring, 3);
        page.Trade.Amount = "1234";
        page.CloseCommand.Execute(null);
        page.Kind = EntryKind.Shatter;
        page.CloseCommand.Execute(null);

        Assert.Equal((Ring, "3", "1234"), (page.Trade.Picker.Item, page.Trade.Quantity, page.Trade.Amount));
    }

    [Fact]
    public void At_the_smallest_window_the_open_form_leaves_the_results_beside_it_and_scrolls_by_itself() => AppThread.Run(() =>
    {
        for (var id = 0; id < 9; id++) log.Save(ACraft($"{id}", 500) with { ItemId = 100 + id, ItemName = $"Anneau {id}" });
        for (var id = 0; id < 4; id++) sessions.Save(new($"{id}", "2026-12-01T10:00:00.000Z", "", null, [new(VitalityRune, 3), new(StrengthRune, 2)]));
        var shown = new TrackingPage { DataContext = page };
        using var window = new HwndSource(new HwndSourceParameters("test", 836, 560) { WindowStyle = 0 }) { RootVisual = shown };
        AppThread.LetBindingsUpdate();
        var wholeWidth = Results().Width;
        Assert.True(Results().Height >= 5 * 44);

        page.Kind = EntryKind.Smithmagic;
        AppThread.LetBindingsUpdate();
        shown.UpdateLayout();
        var form = (FrameworkElement)shown.FindName("FormPanel");
        Assert.True(Results().Width < wholeWidth && Results().Width >= 400 && Results().Height >= 3 * 44);
        Assert.InRange(form.TranslatePoint(new(0, form.ActualHeight), shown).Y, 0, shown.ActualHeight);

        Size Results()
        {
            var table = VisualSearch.AllIn<DataGrid>(shown).Single(grid => grid.IsVisible);
            return new(table.ActualWidth, table.ActualHeight);
        }
    });

    [Theory]
    [InlineData(820)]
    [InlineData(1500)]
    [InlineData(1700)]
    public void Opening_a_form_keeps_the_buttons_of_the_folded_lists_in_view(int width) => AppThread.Run(() =>
    {
        history.Record([.. Enumerable.Range(0, 60).Select(id => new ListedSale("2026-12-01T09:00", "2026-12-01T09:00:00.000Z", 100 + id, $"Anneau {id}{string.Concat(Enumerable.Repeat(" long", id % 7 * 12))}", null, 1, 3954, SaleState.Unsold))], "0", "9", "Alba");
        log.Save(ACraft("a", 500));
        sales.Handle([.. Enumerable.Range(0, 12).Select(hour => Seen($"2026-11-01T{hour + 10}:00", 3000 + hour))], showsWholeList: true);
        (page.ShowsUnsold, page.ShowsWaitingSales) = (true, true);
        var shown = new TrackingPage { DataContext = page };
        using var window = new HwndSource(new HwndSourceParameters("test", width, 880) { WindowStyle = 0 }) { RootVisual = shown };
        AppThread.LetBindingsUpdate();

        page.Kind = EntryKind.Sale;
        AppThread.LetBindingsUpdate();
        shown.UpdateLayout();
        Assert.All(new[] { "Unsold", "WaitingSales" }, name =>
        {
            var list = (ItemsControl)shown.FindName(name);
            var card = VisualSearch.AllIn<CardColumns>(shown).Single().Children.OfType<Border>().Single(border => border.IsAncestorOf(list));
            var ends = VisualSearch.AllIn<Button>(list).Where(button => button.Content is "Ignorer").Select(button => button.TranslatePoint(new(button.ActualWidth, 0), card).X).ToList();
            Assert.NotEmpty(ends);
            Assert.InRange(ends.Max(), 0, card.ActualWidth);
        });
    });

    [Fact]
    public void Explains_what_is_missing_and_saves_nothing()
    {
        page.Trade.Quantity = "0";
        page.Trade.SubmitCommand.Execute(null);

        Assert.Equal(("Choisis l’objet dans la liste.", "Écris un entier positif.", "Renseigne le coût total du craft."), (page.Trade.ItemError, page.Trade.QuantityError, page.Trade.AmountError));
        Assert.Empty(log.Trades);
    }

    [Fact]
    public void Each_message_leaves_once_its_field_is_corrected()
    {
        page.Shatter.Quantity = "0";
        page.Shatter.SubmitCommand.Execute(null);
        Assert.Equal((true, true, true, "Ajoute au moins une rune obtenue."), (page.Shatter.ItemError is not null, page.Shatter.QuantityError is not null, page.Shatter.UnitCostError is not null, page.Shatter.WrongRune?.Error));

        page.Shatter.Quantity = "2";
        page.Shatter.Picker.PickCommand.Execute(Ring);
        Assert.Equal((null, null, true), (page.Shatter.ItemError, page.Shatter.QuantityError, page.Shatter.UnitCostError is not null));
        Assert.Empty(log.Shatters);
    }

    [Fact]
    public void A_refused_form_moves_to_its_first_wrong_field() => AppThread.Run(() =>
    {
        var form = new TradeForm { DataContext = page.Trade };
        using var window = new HwndSource(new HwndSourceParameters("test", 400, 800) { WindowStyle = 0 }) { RootVisual = form };
        AppThread.LetBindingsUpdate();
        page.Trade.SubmitCommand.Execute(null);
        AppThread.LetBindingsUpdate();
        Assert.Equal("Objet", AutomationProperties.GetName((DependencyObject)Keyboard.FocusedElement));

        page.Trade.Picker.Fill(Ring);
        page.Trade.SubmitCommand.Execute(null);
        AppThread.LetBindingsUpdate();
        Assert.Same(form.FindName("AmountField"), Keyboard.FocusedElement);
    });

    [Fact]
    public void The_empty_page_opens_the_craft_form()
    {
        Assert.Equal("Noter un craft", page.EmptyAction);
        page.NoteFirstCraftCommand.Execute(null);
        Assert.Equal((true, TradeKind.Craft, null), (page.IsTrade, page.Trade.Kind, page.EmptyAction));

        log.Save(ACraft("a", 500));
        Assert.Null(page.EmptyMessage);
    }

    [Fact]
    public void An_edited_entry_keeps_its_date_and_deleting_it_empties_the_form()
    {
        log.Save(ACraft("a", 500));
        page.EditCommand.Execute(page.History.Shown[0]);
        Assert.True(page.History.Shown[0].IsEditing);
        page.Trade.Amount = "600";
        page.Trade.SubmitCommand.Execute(null);
        Assert.Equal(("a", "2026-11-30T10:00:00.000Z", 600), (log.Trades[0].Id, log.Trades[0].Date, log.Trades[0].Amount));

        page.EditCommand.Execute(page.History.Shown[0]);
        page.Delete(page.History.Shown[0]);
        Assert.Empty(log.Trades);
        Assert.Equal((false, ""), (page.Trade.IsEditing, page.Trade.Picker.Text));
    }

    [Fact]
    public void What_was_just_saved_can_be_undone()
    {
        page.Trade.Start(TradeKind.Craft, Ring, 1);
        page.Trade.Amount = "1 000";
        page.Trade.SubmitCommand.Execute(null);
        Assert.Equal("Craft enregistré · Anneau Brûlé · 1\u202f000 k", notifications.Message);
        notifications.UndoCommand.Execute(null);
        Assert.Empty(log.Trades);

        log.Save(ACraft("a", 1500));
        page.EditCommand.Execute(page.History.Shown[0]);
        Assert.Equal("1\u202f500", page.Trade.Amount);
        page.Trade.Amount = "600";
        page.Trade.SubmitCommand.Execute(null);
        notifications.UndoCommand.Execute(null);
        Assert.Equal(1500, Assert.Single(log.Trades).Amount);

        page.Shatter.Start(Ring, 1, 100, runes: [(RuneOf(VitalityRune), 5)]);
        page.Shatter.SubmitCommand.Execute(null);
        Assert.Equal("Brisage enregistré · Anneau Brûlé", notifications.Message);
        notifications.UndoCommand.Execute(null);
        Assert.Empty(log.Shatters);
    }

    [Fact]
    public void The_form_opens_to_note_or_edit_and_closing_it_drops_the_edit()
    {
        log.Save(ACraft("a", 500));
        Assert.False(page.IsNoting);
        page.EditCommand.Execute(page.History.Shown[0]);
        Assert.Equal((true, EntryKind.Craft), (page.IsNoting, page.Kind));

        page.CloseCommand.Execute(null);
        Assert.Equal((false, false, false), (page.IsNoting, page.Trade.IsEditing, page.History.Shown[0].IsEditing));
    }

    [Theory]
    [InlineData("Noter un craft (dépense)", EntryKind.Craft)]
    [InlineData("Noter une vente (revenu)", EntryKind.Sale)]
    [InlineData("Noter un brisage (runes)", EntryKind.Shatter)]
    [InlineData("Suivre une forgemagie (dépense)", EntryKind.Smithmagic)]
    public void A_button_that_notes_leaves_the_edited_craft_as_it_is(string button, EntryKind kind) => AppThread.Run(() =>
    {
        log.Save(ACraft("a", 500));
        var shown = new TrackingPage { DataContext = page };
        using var window = new HwndSource(new HwndSourceParameters("test", 1200, 800) { WindowStyle = 0 }) { RootVisual = shown };
        page.EditCommand.Execute(page.History.Shown[0]);
        AppThread.LetBindingsUpdate();

        Press(shown, button);
        Assert.Equal((kind, false, null, false), (page.Kind, page.Trade.IsEditing, page.Trade.Picker.Item, page.History.Shown[0].IsEditing));

        page.NoteSale(Ring, 1, 700);
        page.Trade.SubmitCommand.Execute(null);
        Assert.Equal([ACraft("a", 500)], log.Trades.Where(trade => trade.Kind == TradeKind.Craft), (one, other) => (one.Id, one.Amount, one.Date) == (other.Id, other.Amount, other.Date));
        Assert.Single(log.Trades, trade => trade.Kind == TradeKind.Sale);
    });

    [Theory]
    [InlineData("Noter un craft (dépense)")]
    [InlineData("Noter un brisage (runes)")]
    public void A_button_that_notes_leaves_the_edited_brisage_as_it_is(string button) => AppThread.Run(() =>
    {
        log.Save(new Shatter("b", "2026-11-30T10:00:00.000Z", 7, "Anneau Brûlé", 70, 60, 1, 100, null, [new(VitalityRune, 5, 10)]));
        var shown = new TrackingPage { DataContext = page };
        using var window = new HwndSource(new HwndSourceParameters("test", 1200, 800) { WindowStyle = 0 }) { RootVisual = shown };
        page.EditCommand.Execute(page.History.Shown[0]);
        AppThread.LetBindingsUpdate();

        Press(shown, button);
        Assert.Equal((false, null), (page.Shatter.IsEditing, page.Shatter.Picker.Item));
        Assert.Single(log.Shatters);
    });

    [Fact]
    public void A_button_that_notes_keeps_what_was_typed_in_a_new_form() => AppThread.Run(() =>
    {
        page.NoteCraftCommand.Execute(LedgerRow.Of(ItemLedger.Summarize([ACraft("a", 500)], [])[0], null, new()));
        page.Trade.Quantity = "4";
        var shown = new TrackingPage { DataContext = page };
        using var window = new HwndSource(new HwndSourceParameters("test", 1200, 800) { WindowStyle = 0 }) { RootVisual = shown };
        AppThread.LetBindingsUpdate();

        Press(shown, "Noter un craft (dépense)");
        Press(shown, "Noter une vente (revenu)");
        Assert.Equal((EntryKind.Sale, 7, "4"), (page.Kind, page.Trade.Picker.Item?.Id, page.Trade.Quantity));
    });

    private static void Press(TrackingPage shown, string button)
    {
        var choice = VisualSearch.AllIn<RadioButton>(shown).Single(radio => AutomationProperties.GetName(radio) == button);
        ((ISelectionItemProvider)UIElementAutomationPeer.CreatePeerForElement(choice).GetPattern(PatternInterface.SelectionItem)).Select();
        AppThread.LetBindingsUpdate();
    }

    [Fact]
    public void The_details_of_an_item_stay_open_when_its_amounts_change()
    {
        log.Save(ACraft("a", 500));
        var row = Assert.Single(page.Ledgers.Shown);
        Assert.Equal($"Niv. 60{Environment.NewLine}Dépensé : craft 500 k", row.DetailsText);
        row.Details.IsOpen = true;

        log.Save(ACraft("b", 700));
        Assert.Equal(($"Niv. 60{Environment.NewLine}Dépensé : craft 1\u202f200 k · 600 k / u", true), (page.Ledgers.Shown[0].DetailsText, page.Ledgers.Shown[0].Details.IsOpen));
    }

    [Fact]
    public void A_brisage_adds_up_repeated_runes_and_freezes_their_prices()
    {
        prices.Set(VitalityRune, 10);
        page.Shatter.Start(Ring, 1, 100, runes: [(RuneOf(VitalityRune), 5), (RuneOf(VitalityRune), 2), (RuneOf(StrengthRune), 1)]);
        page.Shatter.SubmitCommand.Execute(null);
        prices.Set(VitalityRune, 99);
        prices.Set(StrengthRune, 3);
        prices.Set(StrengthRune, 4);

        Assert.Equal([new(VitalityRune, 7, 10), new(StrengthRune, 1, 3)], log.Shatters[0].Runes);

        page.EditCommand.Execute(page.History.Shown[0]);
        page.Shatter.Quantity = "2";
        page.Shatter.SubmitCommand.Execute(null);
        Assert.Equal((2L, 10.0), (log.Shatters[0].Quantity, log.Shatters[0].Runes[0].Price));
    }

    [Fact]
    public void Choosing_the_shattered_item_keeps_a_typed_unit_cost()
    {
        prices.Set(Ring.Id, 500);
        page.Shatter.UnitCost = "1234";
        page.Shatter.Picker.PickCommand.Execute(Ring);
        Assert.Equal("1234", page.Shatter.UnitCost);

        page.Shatter.ClearCommand.Execute(null);
        page.Shatter.Picker.PickCommand.Execute(Ring);
        Assert.Equal("500", page.Shatter.UnitCost);
    }

    [Fact]
    public void A_unit_cost_filled_for_an_item_gives_way_to_the_one_of_the_next_item()
    {
        prices.Set(Ring.Id, 500);
        prices.Set(8, 700);
        page.Shatter.Picker.PickCommand.Execute(Ring);
        page.Shatter.Picker.PickCommand.Execute(new GameItem(8, "Anneau Brisé"));
        Assert.Equal("700", page.Shatter.UnitCost);

        page.Shatter.Picker.PickCommand.Execute(new GameItem(9, "Anneau Perdu"));
        Assert.Equal("", page.Shatter.UnitCost);
    }

    [Fact]
    public void A_rune_typed_without_its_prefix_is_understood_and_an_unknown_one_is_named()
    {
        page.Shatter.Start(Ring, 1, 0);
        page.Shatter.Runes[0].Picker.Text = "pa vi";
        page.Shatter.Runes[0].Quantity = "3";
        page.Shatter.AddRuneAfterCommand.Execute(page.Shatter.Runes[0]);
        page.Shatter.Runes[1].Picker.Text = "zzz";
        page.Shatter.SubmitCommand.Execute(null);
        Assert.Equal("Rune inconnue : « zzz ».", page.Shatter.WrongRune?.Error);

        page.Shatter.RemoveRuneCommand.Execute(page.Shatter.Runes[1]);
        page.Shatter.SubmitCommand.Execute(null);
        Assert.Equal("Pa Vi", GameData.SmithmagicRune(Assert.Single(log.Shatters[0].Runes).RuneId)!.ShortName);
    }

    [Fact]
    public async Task A_smithmagic_is_recorded_from_the_falling_stocks_and_saved_with_its_prices()
    {
        log.Save(ACraft("a", 500));
        recorder.StartCommand.Execute(null);
        await recorder.Handle(Seen(100));
        await recorder.Handle(Seen(97));

        var session = Assert.Single(recorder.Sessions);
        Assert.Equal(("Anneau Brûlé", "Lecture en cours · Anneau Brûlé"), (session.Name, recorder.StatusText));
        Assert.Equal((false, "1 prix manquant : Vi"), (session.SaveCommand.CanExecute(null), session.BlockedText));
        session.Runes[0].Price = 20;
        Assert.Equal((true, null), (session.SaveCommand.CanExecute(null), session.BlockedText));
        session.SaveCommand.Execute(null);

        Assert.Empty(sessions.All);
        var saved = log.Trades.Single(trade => trade.Kind == TradeKind.Smithmagic);
        Assert.Equal((7, 60, new TradeRune(VitalityRune, 3, 20)), (saved.ItemId, saved.Amount, Assert.Single(saved.Runes)));
    }

    [Fact]
    public async Task An_exact_known_name_wins_over_a_look_alike_in_the_log()
    {
        log.Save(ALookAlike);
        log.Save(ACraft("exact", 500));

        Assert.Equal((7L, 0), (await RecognisedAsync("ANNEAU BRULÉ"), catalogue.Requests));
    }

    [Fact]
    public async Task A_look_alike_in_the_log_gives_way_to_the_exact_name_on_DofusDb()
    {
        log.Save(ALookAlike);

        Assert.Equal((7L, 1), (await RecognisedAsync("ANNEAU BRULÉ"), catalogue.Requests));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_misread_name_falls_back_on_the_log(bool isOffline)
    {
        catalogue.IsOffline = isOffline;
        log.Save(ACraft("known", 500));

        Assert.Equal((7L, 1), (await RecognisedAsync("ANNEAU BRULX"), catalogue.Requests));
    }

    [Fact]
    public async Task An_item_not_found_while_DofusDb_was_down_is_looked_up_again_later()
    {
        catalogue.IsOffline = true;
        recorder.StartCommand.Execute(null);
        await recorder.Handle(Seen(100));
        await recorder.Handle(Seen(99));
        Assert.Equal((null, 1), (sessions.All[0].Item, catalogue.Requests));

        clock.Advance(TimeSpan.FromSeconds(30));
        await recorder.Handle(Seen(98));
        Assert.Equal(2, catalogue.Requests);

        catalogue.IsOffline = false;
        clock.Advance(TimeSpan.FromSeconds(29));
        await recorder.Handle(Seen(97));
        Assert.Equal(2, catalogue.Requests);

        clock.Advance(TimeSpan.FromSeconds(1));
        await recorder.Handle(Seen(96));
        for (var wait = 0; wait < 100 && sessions.All[0].Item is null; wait++) await Task.Delay(20);
        Assert.Equal((7L, 3), (sessions.All[0].Item?.Id, catalogue.Requests));
    }

    [Fact]
    public async Task An_item_DofusDb_does_not_know_is_looked_up_once()
    {
        recorder.StartCommand.Execute(null);
        for (var stock = 100; stock > 95; stock--)
        {
            await recorder.Handle(Seen(stock, "BAGUE PERDUE"));
            clock.Advance(TimeSpan.FromMinutes(1));
        }
        Assert.Equal((null, 1), (sessions.All[0].Item, catalogue.Requests));
    }

    [Fact]
    public async Task A_saved_smithmagic_resumes_with_its_frozen_prices()
    {
        log.Save(new Trade("fm", "2026-11-30T10:00:00.000Z", TradeKind.Smithmagic, 7, "Anneau Brûlé", 70, 60, 1, 60, 0, [new(VitalityRune, 3, 20)]));
        prices.Set(VitalityRune, 500);
        page.ResumeSmithmagicCommand.Execute(page.History.Shown[0]);
        await recorder.Handle(Seen(50));
        await recorder.Handle(Seen(48));
        recorder.StopCommand.Execute(null);
        recorder.Sessions[0].SaveCommand.Execute(null);

        var saved = Assert.Single(log.Trades);
        Assert.Equal(("fm", "2026-11-30T10:00:00.000Z", 100), (saved.Id, saved.Date, saved.Amount));
    }

    [Fact]
    public void Editing_a_smithmagic_already_open_keeps_what_was_added_to_it()
    {
        log.Save(new Trade("fm", "2026-11-30T10:00:00.000Z", TradeKind.Smithmagic, 7, "Anneau Brûlé", 70, 60, 1, 60, 0, [new(VitalityRune, 3, 20)]));
        page.EditCommand.Execute(page.History.Shown[0]);
        Assert.Equal(new SessionRune(VitalityRune, 3, 20), Assert.Single(sessions.Find("fm")!.Runes));

        var changed = sessions.Find("fm")! with { Item = new(8, "Anneau Brulo", 80, 60), Runes = [new(VitalityRune, 5, 20), new(StrengthRune, 2)] };
        sessions.Save(changed);
        sessions.Save(new("other", "2026-12-01T11:00:00.000Z", "", null, []));
        var reopened = new List<string>();
        recorder.Reopened += reopened.Add;
        page.EditCommand.Execute(page.History.Shown[0]);

        Assert.Equal(["fm", "other"], sessions.All.Select(session => session.Id));
        Assert.Equal(changed.Item, sessions.All[0].Item);
        Assert.Equal(changed.Runes, sessions.All[0].Runes);
        Assert.Equal(["fm"], reopened);
    }

    [Fact]
    public void A_discarded_session_comes_back_with_undo()
    {
        sessions.Save(new("one", "2026-12-01T10:00:00.000Z", "", null, [new(VitalityRune, 3)]));
        recorder.Sessions[0].DiscardCommand.Execute(null);
        Assert.Empty(sessions.All);
        notifications.UndoCommand.Execute(null);
        Assert.Equal("one", Assert.Single(sessions.All).Id);
    }

    [Fact]
    public async Task A_rune_given_back_leaves_the_session()
    {
        log.Save(ACraft("a", 500));
        recorder.StartCommand.Execute(null);
        foreach (var stock in new[] { 100, 97, 100 }) await recorder.Handle(Seen(stock));

        Assert.Empty(Assert.Single(recorder.Sessions).Runes);
        Assert.Empty(Assert.Single(sessions.All).Runes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    public void A_quantity_can_be_emptied_and_leaving_it_removes_the_rune(string typed)
    {
        sessions.Save(new("one", "2026-12-01T10:00:00.000Z", "", null, [new(VitalityRune, 13)]));
        var rune = recorder.Sessions[0].Runes[0];
        rune.Count = typed;
        Assert.Equal((typed, 13L), (rune.Count, sessions.All[0].Runes[0].Count));

        rune.FinishCountCommand.Execute(null);
        Assert.Empty(recorder.Sessions[0].Runes);
        notifications.UndoCommand.Execute(null);
        Assert.Equal("13", recorder.Sessions[0].Runes[0].Count);
    }

    [Fact]
    public void An_emptied_quantity_can_be_typed_again()
    {
        sessions.Save(new("one", "2026-12-01T10:00:00.000Z", "", null, [new(VitalityRune, 13)]));
        var rune = recorder.Sessions[0].Runes[0];
        rune.Count = "";
        rune.Count = "7";
        rune.FinishCountCommand.Execute(null);

        Assert.Equal(("7", 7L), (rune.Count, sessions.All[0].Runes[0].Count));
    }

    [Fact]
    public void Changing_a_quantity_keeps_the_order_of_the_sessions()
    {
        sessions.Save(new("old", "2026-12-01T10:00:00.000Z", "", null, [new(VitalityRune, 3)]));
        sessions.Save(new("new", "2026-12-01T11:00:00.000Z", "", null, [new(VitalityRune, 1)]));
        recorder.Sessions[1].Runes[0].Count = "8";

        Assert.Equal([("new", 1L), ("old", 8L)], sessions.All.Select(session => (session.Id, session.Runes[0].Count)));
    }

    private static Rune RuneOf(int id) => GameData.SmithmagicRune(id)!;

    private static ListedSale UnsoldLot(string at, long price) => new(at, at + ":00.000Z", Ring.Id, Ring.Name, null, 10, price, SaleState.Unsold);

    private static SeenSale Seen(string soldAt, long amount) => new(new(soldAt, Ring.Id, 1, amount), $"{soldAt}:00.000Z", SessionItem.Of(Ring));

    private static Trade ACraft(string id, long amount) => new(id, "2026-11-30T10:00:00.000Z", TradeKind.Craft, 7, "Anneau Brûlé", 70, 60, 1, amount, 0, []);

    private static Trade ALookAlike => ACraft("look-alike", 500) with { Date = "2026-12-01T10:00:00.000Z", ItemId = 8, ItemName = "Anneau Brulo" };

    private async Task<long?> RecognisedAsync(string name)
    {
        recorder.StartCommand.Execute(null);
        for (var stock = 100; stock > 95; stock--) await recorder.Handle(Seen(stock, name));
        for (var wait = 0; wait < 100 && sessions.All[0].Item is null; wait++) await Task.Delay(20);
        return Assert.Single(sessions.All).Item?.Id;
    }

    private static ForgeUpdate Seen(int stock, string name = "ANNEAU BRULÉ") =>
        new(ForgeStatus.Watching, new(name, null, [new(71, 100, 43, false, "Vitalité", "43 Vitalité") { Stock = [stock, 0, 0] }]));

    private sealed class NoForgeWatch : IForgeWatch
    {
        public void Start()
        {
        }

        public void Stop()
        {
        }

        public void Dispose()
        {
        }
    }
}
