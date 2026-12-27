using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Inventories;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

[Collection(nameof(GlobalHotkey))]
public sealed class MultiAccountPageTests : IDisposable
{
    private static readonly GameItem Stapes = new(1, "Étrier d’essai", 60, null, IconUrl: DofusDbClient.IconUrl(40));

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly SettingsStore settings;
    private readonly CharacterItemsArchive archive;
    private readonly Desktop desktop = new();
    private readonly WatchByHand watch = new();
    private readonly HashSet<string> taken = [];
    private bool wentToSettings;

    public MultiAccountPageTests()
    {
        database = data.Open();
        settings = new(database);
        archive = new(data.Directory.CharacterItemsFolder);
        GlobalHotkey.Register = (_, shortcut) => !taken.Contains(shortcut.Label);
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void Clicking_a_character_brings_its_window_forward() => OnPage((page, _) =>
    {
        desktop.Open("Alba", "Brune");
        page.Refresh();
        page.OpenCommand.Execute(page.Accounts[1]);
        Assert.Equal(2, desktop.Front);
    });

    [Fact]
    public void A_refusal_is_said_on_the_character_until_the_game_is_in_front() => OnPage((page, _) =>
    {
        desktop.Open("Alba", "Brune");
        desktop.Refuses = true;
        page.Refresh();
        page.OpenCommand.Execute(page.Accounts[1]);
        Assert.Equal([false, true], page.Accounts.Select(row => row.IsRefused));
        desktop.Front = 2;
        page.Refresh();
        Assert.DoesNotContain(page.Accounts, row => row.IsRefused);
    });

    [Fact]
    public void Each_character_says_what_was_read_and_the_closed_ones_come_last() => OnPage((page, _) =>
    {
        var now = DateTimeOffset.Now;
        archive.Save(new("Alba", [ReadAt(ItemPlace.Inventory, now.AddMinutes(-5.5))]));
        archive.Save(new("Zoé", [ReadAt(ItemPlace.Inventory, now.AddDays(-3.5)), ReadAt(ItemPlace.Bank, now.AddHours(-2.5))]));
        desktop.Open("Brune", "Alba");
        page.Refresh();
        Load(page);
        Assert.Equal(
            [
                ("Brune", true, "Inventaire et banque jamais lus"),
                ("Alba", true, "Inventaire lu il y a 5 min · Banque jamais lue"),
                ("Zoé", false, "Inventaire lu il y a 3 j · Banque lue il y a 2 h"),
            ],
            page.Accounts.Select(row => (row.Name, row.IsOpen, row.Reading)));
    });

    [Fact]
    public void A_new_reading_shows_on_its_character() => OnPage((page, _) =>
    {
        desktop.Open("Alba");
        page.Refresh();
        Load(page);
        archive.Save(new("Alba", [ReadAt(ItemPlace.Bank, DateTimeOffset.Now)]));
        Until(() => page.Accounts[0].Reading == "Inventaire jamais lu · Banque lue à l’instant");
    });

    [Fact]
    public void A_result_says_beforehand_whether_its_character_is_open() => OnPage((page, _) =>
    {
        archive.Save(WithStapes("Alba"));
        archive.Save(WithStapes("Brune"));
        desktop.Open("Alba", "Cyan");
        page.Refresh();
        page.Finder.Picker.PickCommand.Execute(Stapes);
        Until(() => page.Finder.Results.Count == 2);
        Assert.Equal([("Alba", true), ("Brune", false)], page.Finder.Results.Select(result => (result.Character, result.IsOpen)));

        desktop.Open("Brune");
        page.Refresh();
        Assert.Equal([("Alba", false), ("Brune", true)], page.Finder.Results.Select(result => (result.Character, result.IsOpen)));
    });

    [Fact]
    public void The_page_says_what_to_do_when_nothing_was_read_or_seen() => OnPage((page, options) =>
    {
        Load(page);
        Assert.StartsWith("Rien n’a encore été lu.", page.Finder.NextStep);

        archive.Save(new("Alba", [ReadAt(ItemPlace.Bank, DateTimeOffset.Now)]));
        Until(() => page.Finder.NextStep is null);
        page.Finder.Picker.PickCommand.Execute(Stapes);
        Until(() => page.Finder.NotSeen == "Pas vu chez Alba.");
        Assert.StartsWith("Ouvre les inventaires et banques", page.Finder.NextStep);

        options.IsReading = false;
        Assert.Null(page.Finder.NextStep);
    });

    [Fact]
    public void A_taken_shortcut_is_marked_where_it_is_shown() => OnPage((page, _) =>
    {
        desktop.Open("Alba", "Brune");
        desktop.Front = 1;
        page.Refresh();
        Assert.Equal((false, false, null, null), (page.NextShortcut!.IsTaken, page.ClickModeShortcut!.IsTaken, page.SwitchingShortcutRemedy, page.ClickModeShortcutRemedy));

        taken.UnionWith(["Ctrl+Alt+2", "Ctrl+Alt+C"]);
        page.Options.HasShortcuts = false;
        page.Options.HasShortcuts = true;
        Assert.Equal([false, true], page.Accounts.Select(row => row.Shortcut!.IsTaken));
        Assert.Equal((false, true), (page.NextShortcut!.IsTaken, page.ClickModeShortcut!.IsTaken));
        Assert.All([page.SwitchingShortcutRemedy, page.ClickModeShortcutRemedy], Assert.NotNull);
    });

    [Fact]
    public void The_moved_options_keep_their_saved_values_and_act_at_once()
    {
        settings.Write("raccourcis-multicompte", "False");
        settings.Write("lecture-inventaires", "False");
        OnPage((page, options) =>
        {
            desktop.Open("Alba");
            page.Refresh();
            Assert.Equal((false, false, null), (page.ShowsShortcuts, watch.IsOn, page.Accounts[0].Shortcut));

            options.HasShortcuts = options.IsReading = true;
            Assert.Equal((true, true, "Ctrl+Alt+1"), (page.ShowsShortcuts, watch.IsOn, page.Accounts[0].Shortcut?.Keys));
            page.OpenSettingsCommand.Execute(null);
            Assert.True(wentToSettings);
        });
        Assert.Equal(("True", "True"), (settings.Read("raccourcis-multicompte"), settings.Read("lecture-inventaires")));
    }

    private static ItemList ReadAt(ItemPlace place, DateTimeOffset time) => new(place, 0, [new(new(new byte[CellPicture.ByteCount]), 1, time)]);

    private static CharacterItems WithStapes(string character)
    {
        var screen = new InventoryScreen();
        var sight = screen.SightOfAsync(screen.Frame("inventory_top.png"), DateTimeOffset.Now).GetAwaiter().GetResult()!;
        var items = new CharacterItems(character, []);
        items.Note(sight, DateTimeOffset.Now);
        return items;
    }

    private static void Load(MultiAccountViewModel page)
    {
        var loading = page.Finder.LoadReadingsAsync();
        Until(() => loading.IsCompleted);
    }

    private static void Until(Func<bool> isDone)
    {
        var waited = Stopwatch.StartNew();
        while (!isDone())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(20), "The page did not change in time.");
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Thread.Sleep(5);
        }
    }

    private void OnPage(Action<MultiAccountViewModel, MultiAccountOptions> check) => WindowsThread.Run(() =>
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var options = new MultiAccountOptions(settings);
        var switcher = new AccountSwitcher(desktop, new(settings), new(data.Directory.ClickModeLogFile, TimeProvider.System));
        var dofusDb = new FakeDofusDb { Icon = File.ReadAllBytes(InventoryScreen.Fixture("stapes_icon.png")) }.Client();
        var items = new ItemSuggestions(dofusDb, new(dofusDb, data.Directory.CatalogueFile));
        using var finder = new ItemFinderViewModel(options, archive, items, new(dofusDb, data.Directory.IconsFolder, ImageConversion.WithTransparency), switcher, watch, dispatcher);
        using var page = new MultiAccountViewModel(options, switcher, finder, new CaptureOverlay(), dispatcher, () => wentToSettings = true);
        check(page, options);
    });

    private sealed class WatchByHand : IInventoryWatch
    {
        public bool IsOn { get; private set; }

        public void Start() => IsOn = true;

        public void Stop() => IsOn = false;

        public void Dispose() => Stop();
    }

    private sealed class Desktop : IGameWindows
    {
        private readonly Dictionary<string, nint> handles = [];
        private string[] characters = [];

        public nint Front { get; set; }
        public bool Refuses { get; set; }

        public void Open(params string[] names)
        {
            characters = names;
            foreach (var name in names) handles.TryAdd(name, handles.Count + 1);
        }

        public IReadOnlyList<GameWindow> Open() => [.. characters.Select(name => new GameWindow(handles[name], $"{name} - Cra - 3.0 - Release"))];

        public nint GameAreaAt(int x, int y) => 0;

        public bool WaitForFront(nint window) => Front == window;

        public bool Show(nint window, IReadOnlyList<nint> games, int x, int y) => BringForward(window);

        public bool BringForward(nint window)
        {
            if (!Refuses) Front = window;
            return !Refuses;
        }
    }
}
