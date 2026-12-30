using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Markup;
using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Inventories;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Smithmagic;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.TreasureHunts;

namespace AtelierDofus.App;

public partial class App : Application
{

    private readonly Stack<IDisposable> resources = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = French.Culture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = French.Culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(French.Culture.IetfLanguageTag)));
        ClearButton.LeaveFocusInTheBox();
        ClickAway.LeavesTheBoxIn(typeof(Window));

        DataDirectory directory;
        try
        {
            directory = StartupData.DirectoryFrom(e.Args);
        }
        catch (DataDirectoryRequiredException error)
        {
            StartupRefusal.Refuse(error.Message);
            return;
        }
        if (SingleInstance.TryStart(directory.Path, () => Dispatcher.InvokeAsync(() => (MainWindow as MainWindow)?.BringToFront())) is not { } instance)
        {
            Shutdown();
            return;
        }
        resources.Push(instance);

        try
        {
            Compose(Own(AtelierDatabase.Open(directory)));
        }
        catch (Exception error)
        {
            Trace.TraceError(error.ToString());
            MessageBox.Show(StartupFailure.Message(error, directory), "Atelier Dofus ne peut pas démarrer", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        while (resources.TryPop(out var resource)) resource.Dispose();
        base.OnExit(e);
    }

    private T Own<T>(T resource) where T : IDisposable
    {
        resources.Push(resource);
        return resource;
    }

    private void Compose(AtelierDatabase database)
    {
        var settings = new SettingsStore(database);
        var prices = new PriceStore(database);
        var log = new TradeLog(database, prices);
        var sessions = new SmithmagicSessionStore(database, log);
        var crafts = new CraftListStore(database);
        var stables = new StableStore(database);
        var gameSales = new GameSaleStore(database, log);
        var gameHistory = new GameHistoryStore(database);
        var knownItems = new KnownItemStore(database);
        var catalog = new DofusDbClient(Own(DofusDbClient.CreateHttpClient()));
        var notifications = new Notifications();
        var hotkey = Own(new GlobalHotkey());
        var multiAccount = new MultiAccountOptions(settings);
        var settingsPage = new SettingsViewModel(settings, hotkey, database.Directory, multiAccount);

        var names = Own(new CatalogueRefresher(new ItemCatalogue(catalog, database.Directory.CatalogueFile)));
        var matcher = new MarketItemMatcher(catalog, names.Catalogue);
        names.Start();
        var capture = new PriceCapture(prices, knownItems, matcher, new ReviewStore(database, new PngFiles()));
        var overlay = new CaptureOverlay();
        var reader = new UpscalingTextReader(new WindowsTextRecognizer());
        var coordinator = Own(new CaptureCoordinator(reader, capture, new SalesCapture(gameSales, log, names.Catalogue, settings, gameHistory), gameSales, overlay, Dispatcher));
        coordinator.Saved += saved => notifications.Show(saved.Summary(), () => coordinator.Undo(saved));
        coordinator.SalesHandled += match => notifications.Show(match.Heading(), match.Added.Count > 0 ? () => coordinator.Undo(match) : null);
        coordinator.SalesTakenBack += match => notifications.Show(match.TakenBack(), () => coordinator.PutBack(match));
        coordinator.Failed += message => notifications.Show(message);
        hotkey.Pressed += () => _ = coordinator.CaptureGameAsync();

        var book = new PriceBook(prices, knownItems);
        var costs = new CraftCosts(catalog, book);
        var items = new ItemSuggestions(catalog, names.Catalogue);
        ShellViewModel? shell = null;
        Section? trackingSection = null;
        ShatterCalculatorViewModel? shatterPage = null;
        Section? shatterSection = null;
        Section? pricesSection = null;
        Section? settingsSection = null;
        TrackingViewModel? trackingPage = null;
        void NoteSale(GameItem item, long? price)
        {
            trackingPage!.NoteSale(item, 1, price);
            shell!.Current = trackingSection!;
        }
        void OpenShatter(GameItem item, bool goesToMissingPrice)
        {
            shatterPage!.Open(item, goesToMissingPrice);
            shatterPage.OfferWayBack(pricesSection!.Label, () => shell!.Current = pricesSection);
            shell!.Current = shatterSection!;
        }
        var pricesPage = new PricesViewModel(catalog, prices, knownItems, new BackupTransfer(database, prices, log), crafts, notifications, log, OpenShatter, NoteSale);
        var recorder = Own(new RecorderViewModel(sessions, new SmithmagicRecorder(sessions, log, catalog), book, items, notifications,
            handle => new ForgeWatchService(reader, update => Dispatcher.InvokeAsync(() => handle(update)).Task.Unwrap())));
        trackingPage = new TrackingViewModel(log, prices, book, gameSales, gameHistory, notifications, new TradeFormViewModel(log, book, costs, items, item => shell!.OpenItemCommand.Execute(item), notifications), new ShatterFormViewModel(log, book, costs, items, notifications), recorder);

        shatterPage = new ShatterCalculatorViewModel(log, prices, book, costs, catalog, items, reader, note =>
        {
            trackingPage.NoteShatter(note.Item, 1, note.UnitCost, note.Coefficient, note.Runes);
            shell!.Current = trackingSection!;
        });

        var craftPage = new CraftListViewModel(crafts, prices, book, catalog, items, notifications);

        var smithmagicPage = new SmithmagicSearchViewModel(new EquipmentCatalogue(catalog, database.Directory.EquipmentFolder), prices, book);

        var breedingPage = Own(new BreedingViewModel(stables, prices, book, reader, notifications, new BirthWatchService(reader, Dispatcher), Names.TryCopy));

        var huntPage = Own(new TreasureHuntViewModel(new HuntTracker(new ClueBook(catalog, new(database.Directory.HuntCluesFile))), new HuntPictures(database.Directory.UnknownHuntsFolder, new PngFiles()), Names.TryCopy, () => DofusWindow.InForeground() is not null, coordinator.ShowHunt));
        coordinator.HuntSeen += huntPage.Handle;

        var seenItems = new CharacterItemsArchive(database.Directory.CharacterItemsFolder);
        var clickModeLog = new ClickModeLog(database.Directory.ClickModeLogFile, TimeProvider.System);
        var accounts = new AccountSwitcher(new GameWindows(clickModeLog), new AccountRoster(settings), clickModeLog);
        var itemFinder = Own(new ItemFinderViewModel(multiAccount, seenItems, items, new ItemIconStore(catalog, database.Directory.IconsFolder, ImageConversion.WithTransparency), accounts, new InventoryWatchService(reader, seenItems), Dispatcher));
        var accountsPage = Own(new MultiAccountViewModel(multiAccount, accounts, itemFinder, overlay, Dispatcher, () => shell!.Current = settingsSection!));

        var harebourgPage = Own(new HarebourgViewModel(settings));

        pricesSection = new("Prix", "\uE8EC", pricesPage);
        trackingSection = new("Suivi des objets", "\uE9D9", trackingPage);
        shatterSection = new("Calcul de brisage", "\uE8EF", shatterPage);
        settingsSection = new("Réglages", "\uE713", settingsPage);
        var reviews = new ReviewsViewModel(capture, matcher, notifications);
        coordinator.ImageReadingStarted += () => notifications.Show("Lecture de la capture…");
        coordinator.ImageNeedsReview += () =>
        {
            notifications.DismissCommand.Execute(null);
            reviews.ExpandCommand.Execute(null);
        };
        shell = new ShellViewModel(
            [pricesSection, new("Liste de craft", "\uE9D5", craftPage), new("Items FM", "\uE735", smithmagicPage), shatterSection, new("Élevage", "\uEB51", breedingPage), trackingSection, new("Chasse au trésor", "\uE707", huntPage), new("Multicompte", "\uE716", accountsPage), new("Comte Harebourg", "\uE81D", harebourgPage), settingsSection],
            reviews,
            notifications,
            settings,
            coordinator.Watch);
        huntPage.IsOn = shell.IsFollowingHunts;
        shell.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(ShellViewModel.IsFollowingHunts)) return;
            huntPage.IsOn = shell.IsFollowingHunts;
            if (!huntPage.IsOn) coordinator.HideHunt();
        };

        var window = new MainWindow(shell, coordinator);
        MainWindow = window;
        Own(new TrayIcon(shell, window, settings, Shutdown));
        window.Show();
    }
}
