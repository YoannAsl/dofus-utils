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
        await WaitFor(() => panel.Suggestions.Count == 1);

        panel.SearchText = "zzz";
        await WaitFor(() => panel.SearchStatus == "Aucun objet trouvé.");
        Assert.Empty(panel.Suggestions);

        panel.SearchText = "Blé";
        await WaitFor(() => panel is { SearchStatus: null, Suggestions: [{ Id: 289 }] });
    }

    [Fact]
    public async Task Going_back_to_the_read_name_ends_the_search_in_progress()
    {
        await FailAsync(7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new());
        await WaitFor(() => panel.Suggestions.Count == 1);

        dofusDb.Answers = new TaskCompletionSource().Task;
        panel.SearchText = "zzz";
        await WaitFor(() => panel.SearchStatus == "Recherche…");
        dofusDb.Answers = Task.CompletedTask;
        panel.SearchText = "Blé";
        await WaitFor(() => panel is { SearchStatus: null, Suggestions: [{ Id: 289 }] });
    }

    [Fact]
    public async Task A_suspicious_price_is_confirmed_beside_the_saved_one()
    {
        prices.Set(289, 5000);
        await FailAsync(7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new()) { SelectedItem = Wheat };

        Assert.Equal(("288", "Confirmer 288 k", "Prix enregistré : 5\u202f000 k/u"), (panel.PriceText, panel.SaveLabel, panel.SavedPriceText));
        panel.PriceText = "7288";
        Assert.Equal("Enregistrer", panel.SaveLabel);
    }

    [Fact]
    public async Task Enter_saves_the_price_from_its_own_box_only()
    {
        await FailAsync(7000, [new(1, 288)]);

        WindowsThread.Run(() =>
        {
            var app = new Application();
            app.Resources = (ResourceDictionary)Application.LoadComponent(new Uri("/AtelierDofus;component/Views/Shared.xaml", UriKind.Relative));
            var panel = new ReviewPanel { DataContext = new ReviewsViewModel(capture, matcher, new()) { SelectedItem = Wheat } };
            var elsewhere = new TextBox();
            using var window = new HwndSource(new HwndSourceParameters("test", 400, 800) { WindowStyle = 0 }) { RootVisual = new StackPanel { Children = { elsewhere, panel } } };

            PressEnterIn(elsewhere);
            Assert.Null(prices.Get(289));
            PressEnterIn((TextBox)panel.FindName("PriceField"));
            Assert.Equal(288, prices.Get(289));
            app.Shutdown();
        });
    }

    [Fact]
    public async Task In_a_small_window_the_panel_waits_to_be_opened()
    {
        await FailAsync(7000, [new(1, 288)]);
        var panel = new ReviewsViewModel(capture, matcher, new()) { CoversPage = true };
        Assert.Equal((false, true), (panel.IsShown, panel.IsWaiting));

        panel.ExpandCommand.Execute(null);
        Assert.Equal((true, false), (panel.IsShown, panel.IsWaiting));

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

    private async Task FailAsync(long? average, LotOffer[] lots, params AuctionWarning[] warnings) =>
        Assert.IsType<CaptureOutcome.ToReview>(await capture.HandleAsync(new("Blé", average, lots, warnings, new(default, default, 1)), new PixelImage(40, 30), CaptureTrigger.Requested));
}
