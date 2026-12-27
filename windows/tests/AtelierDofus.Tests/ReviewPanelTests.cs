using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Tests;

public sealed class ReviewPanelTests : IDisposable
{
    private static readonly GameItem Wheat = new(289, "Blé", 1);

    private readonly FakeDofusDb dofusDb = new((289, "ble", "Blé"));
    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly PriceStore prices;
    private readonly PriceCapture capture;
    private readonly MarketItemMatcher matcher;

    public ReviewPanelTests()
    {
        var client = dofusDb.Client();
        database = data.Open();
        prices = new(database);
        matcher = new(client, new ItemCatalogue(client, data.Directory.CatalogueFile));
        capture = new(prices, new(database), matcher, new(database, new PngFiles()));
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public async Task The_lots_keep_their_quantity_apart_from_their_price()
    {
        await FailAsync(null, [new(1, 48), new(10, 450)], AuctionWarning.PriceDigitsMissing);
        Assert.Equal("×1 · 48 k   ×10 · 450 k", new ReviewsViewModel(capture, matcher, new()).Lots);
    }

    [Theory]
    [InlineData(AuctionWarning.PriceDigitsMissing)]
    [InlineData(AuctionWarning.PriceMissing)]
    public async Task No_price_is_offered_when_one_was_not_read_in_full(AuctionWarning warning)
    {
        await FailAsync(null, [new(1, 288), new(1, 3_442_288)], warning);
        var panel = new ReviewsViewModel(capture, matcher, new());

        panel.SelectedItem = Wheat;
        Assert.Equal("", panel.PriceText);
        Assert.False(panel.SaveCommand.CanExecute(null));

        panel.PriceText = "3 442 288";
        panel.SelectedItem = Wheat with { Name = "Blé bis" };
        Assert.Equal(("3 442 288", "Enregistrer"), (panel.PriceText, panel.SaveLabel));
        panel.SaveCommand.Execute(null);
        Assert.Equal(3_442_288, prices.Get(289));
    }

    [Fact]
    public async Task Choosing_the_item_keeps_a_typed_price()
    {
        await FailAsync(7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new()) { PriceText = "300" };

        panel.SelectedItem = Wheat;
        Assert.Equal("300", panel.PriceText);

        panel.PriceText = "";
        panel.SelectedItem = Wheat with { Name = "Blé bis" };
        Assert.Equal("288", panel.PriceText);
    }

    [Fact]
    public async Task The_offered_price_follows_the_item_even_once_it_is_spaced()
    {
        await FailAsync(null, [new(1, 7288), new(10, 50_000)], AuctionWarning.QuantitiesAssumed);
        var panel = new ReviewsViewModel(capture, matcher, new());
        var offered = long.Parse(panel.PriceText);
        Assert.NotEqual(7288, offered);

        panel.PriceText = French.Number(offered);
        panel.SelectedItem = GameData.BreedingFuels[0].ToItem();
        Assert.Equal("7288", panel.PriceText);
    }

    [Fact]
    public async Task Going_back_to_the_read_name_brings_back_its_suggestions()
    {
        await FailAsync(7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new());
        await WaitFor(() => panel.CanChangeItem);
        panel.ChangeItemCommand.Execute(null);
        await WaitFor(() => panel.Picker.Suggestions.Count == 1);

        panel.Picker.Text = "zzz";
        await WaitFor(() => panel.Picker.Status == "Aucun objet trouvé.");
        Assert.Empty(panel.Picker.Suggestions);

        panel.Picker.Text = "Blé";
        await WaitFor(() => panel.Picker is { Status: null, Suggestions: [{ Id: 289 }] });
    }

    [Fact]
    public async Task Going_back_to_the_read_name_ends_the_search_in_progress()
    {
        await FailAsync(7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new());
        await WaitFor(() => panel.CanChangeItem);
        panel.ChangeItemCommand.Execute(null);
        await WaitFor(() => panel.Picker.Suggestions.Count == 1);

        dofusDb.Answers = new TaskCompletionSource().Task;
        panel.Picker.Text = "zzz";
        await WaitFor(() => panel.Picker.Status == "Recherche…");
        dofusDb.Answers = Task.CompletedTask;
        panel.Picker.Text = "Blé";
        await WaitFor(() => panel.Picker is { Status: null, Suggestions: [{ Id: 289 }] });
    }

    [Fact]
    public async Task A_suspicious_price_is_confirmed_beside_the_saved_one()
    {
        prices.Set(289, 5000);
        await FailAsync(7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new()) { SelectedItem = Wheat };

        Assert.Equal(("288", "Confirmer 288 k", "5\u202f000 k"), (panel.PriceText, panel.SaveLabel, panel.SavedPriceText));
        panel.PriceText = "7288";
        Assert.Equal("Enregistrer", panel.SaveLabel);
    }

    [Fact]
    public async Task A_recognised_item_hides_the_choice_until_it_is_asked_for()
    {
        await FailAsync(7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new());
        await WaitFor(() => panel.SelectedItem?.Id == 289);
        Assert.Equal((false, true), (panel.IsChoosingItem, panel.CanChangeItem));

        panel.ChangeItemCommand.Execute(null);
        Assert.Equal((true, true, "Blé", false), (panel.IsChoosingItem, panel.CanKeepItem, panel.Picker.Text, panel.SaveCommand.CanExecute(null)));

        panel.StepBackCommand.Execute(null);
        Assert.Equal((false, 289, true), (panel.IsChoosingItem, panel.SelectedItem?.Id, panel.IsShown));
        panel.StepBackCommand.Execute(null);
        Assert.False(panel.IsShown);
    }

    [Fact]
    public async Task An_unrecognised_item_is_chosen_with_the_arrows_and_Enter()
    {
        await FailAsync("Zzz", 7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new());
        await WaitFor(() => panel is { IsChoosingItem: true, Picker.Status: "Aucun objet trouvé." });
        Assert.Equal((false, null), (panel.CanKeepItem, panel.SelectedItem));

        panel.Picker.Text = "Blé";
        await WaitFor(() => panel.Picker.Suggestions.Count == 1);
        panel.Picker.MoveHighlight(1);
        panel.Picker.PickHighlightedOrFirstCommand.Execute(null);
        Assert.Equal((false, 289, "Enregistrer", "Nom lu : Zzz"), (panel.IsChoosingItem, panel.SelectedItem?.Id, panel.SaveLabel, panel.ReadName));
        panel.SaveCommand.Execute(null);
        Assert.Equal(288, prices.Get(289));
    }

    [Fact]
    public async Task Enter_saves_the_price_from_its_own_box_only()
    {
        await FailAsync(7000, [new(1, 288)]);

        AppThread.Run(() =>
        {
            var panel = new ReviewPanel { DataContext = new ReviewsViewModel(capture, matcher, new()) { SelectedItem = Wheat } };
            var elsewhere = new TextBox();
            using var window = new HwndSource(new HwndSourceParameters("test", 400, 800) { WindowStyle = 0 }) { RootVisual = new StackPanel { Children = { elsewhere, panel } } };

            PressEnterIn(elsewhere);
            Assert.Null(prices.Get(289));
            PressEnterIn((TextBox)panel.FindName("PriceField"));
            Assert.Equal(288, prices.Get(289));
        });
    }

    [Fact]
    public async Task In_a_small_window_the_panel_waits_to_be_opened()
    {
        await FailAsync(7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new()) { CoversPage = true };
        Assert.Equal((false, true, 1), (panel.IsShown, panel.IsWaiting, panel.Count));

        panel.IsShown = true;
        Assert.Equal((true, true), (panel.IsShown, panel.IsWaiting));

        panel.DismissCommand.Execute(null);
        await FailAsync(7000, [new(1, 290)]);
        Assert.Equal((false, true), (panel.IsShown, panel.IsWaiting));

        panel.CoversPage = false;
        Assert.True(panel.IsShown);
    }

    [Fact]
    public async Task An_ignored_capture_comes_back_with_undo()
    {
        await FailAsync(7000, [new(1, 288)]);
        var notifications = new Notifications();
        var panel = new ReviewsViewModel(capture, matcher, notifications);
        var ignored = panel.Review!;

        panel.DismissCommand.Execute(null);
        Assert.Equal(("Capture ignorée · Blé", null, 0), (notifications.Message, panel.Review, new ReviewStore(database, new PngFiles()).All.Count));

        notifications.UndoCommand.Execute(null);
        Assert.Equal((ignored.Reading, ignored.SeenAt), (panel.Review!.Reading, panel.Review.SeenAt));
        Assert.NotNull(panel.Preview);
        Assert.Single(new ReviewStore(database, new PngFiles()).All);
    }

    private static async Task WaitFor(Func<bool> isTrue)
    {
        for (var attempt = 0; attempt < 100 && !isTrue(); attempt++) await Task.Delay(20);
        Assert.True(isTrue());
    }

    private static void PressEnterIn(TextBox box)
    {
        Assert.Same(box, Keyboard.Focus(box));
        InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box), 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
    }

    private Task FailAsync(long? average, LotOffer[] lots, params AuctionWarning[] warnings) => FailAsync("Blé", average, lots, warnings);

    private async Task FailAsync(string name, long? average, LotOffer[] lots, params AuctionWarning[] warnings) =>
        Assert.IsType<CaptureOutcome.ToReview>(await capture.HandleAsync(new(name, average, lots, warnings, new(default, default, 1)), new PixelImage(40, 30), CaptureTrigger.Requested));
}
