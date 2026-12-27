using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net.Http;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Inventories;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class FoundItemViewModel(FoundItem found, bool isSure) : ObservableObject
{
    public string Character { get; } = found.Character;
    public string Place { get; } = found.Place == ItemPlace.Bank ? "Banque" : "Inventaire";
    public string Quantity { get; } = found.Item.Quantity is { } quantity ? $"× {French.Number(quantity)}" : "Quantité non lue";
    public BitmapSource Picture { get; } = ImageConversion.ToBitmap(found.Item.Picture.ToImage());
    public bool IsUnsure { get; } = !isSure;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    public partial string Seen { get; private set; } = SeenAgo(found);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial bool IsRefused { get; set; }

    public string Summary => $"{Character}, {(IsOpen ? "" : "pas ouvert, ")}{Quantity}, {(IsUnsure ? "à vérifier, " : "")}{Place}, {Seen}";

    public void Refresh() => Seen = SeenAgo(found);

    private static string SeenAgo(FoundItem found) => $"Vu {French.Ago(DateTimeOffset.Now - found.Item.SeenAt)}";
}

public sealed partial class ItemFinderViewModel : ObservableObject, IDisposable
{
    private const int MostNames = 3;
    private const int MostResults = 40;
    private static readonly TimeSpan AgePace = TimeSpan.FromSeconds(30);

    private readonly MultiAccountOptions options;
    private readonly CharacterItemsArchive archive;
    private readonly ItemSuggestions items;
    private readonly ItemIconStore icons;
    private readonly AccountSwitcher switcher;
    private readonly IInventoryWatch watch;
    private readonly Dispatcher dispatcher;
    private readonly DispatcherTimer ages;
    private readonly Dictionary<string, CharacterReadings> readings = [];
    private CancellationTokenSource? searching;
    private bool areReadingsLoaded;

    public ItemFinderViewModel(MultiAccountOptions options, CharacterItemsArchive archive, ItemSuggestions items, ItemIconStore icons, AccountSwitcher switcher, IInventoryWatch watch, Dispatcher dispatcher)
    {
        this.options = options;
        this.archive = archive;
        this.items = items;
        this.icons = icons;
        this.switcher = switcher;
        this.watch = watch;
        this.dispatcher = dispatcher;
        ages = new(AgePace, DispatcherPriority.Background, (_, _) => ShowAges(), dispatcher);
        Picker = new(items.AnyAsync, "Objet à retrouver", "Aucun objet trouvé.");
        Picker.Picked += item => _ = SearchAsync(item);
        Picker.Edited += Clear;
        archive.Changed += OnRead;
        options.PropertyChanged += OnOptionChanged;
        if (options.IsReading) watch.Start();
    }

    public event Action? ReadingsChanged;

    public MultiAccountOptions Options => options;

    public ItemPickerViewModel Picker { get; }

    public ObservableCollection<FoundItemViewModel> Results { get; } = [];

    public IEnumerable<string> KnownCharacters => readings.Keys;

    [ObservableProperty]
    public partial string? Status { get; private set; }

    [ObservableProperty]
    public partial string? NotSeen { get; private set; }

    [ObservableProperty]
    public partial string? NextStep { get; private set; }

    public string? ReadingOf(string character)
    {
        if (!areReadingsLoaded) return null;
        var known = readings.GetValueOrDefault(character);
        return known is null or { Inventory: null, Bank: null } ? "Inventaire et banque jamais lus"
            : $"Inventaire {Read(known.Inventory, "lu", "jamais lu")} · Banque {Read(known.Bank, "lue", "jamais lue")}";

        static string Read(DateTimeOffset? seen, string read, string never) => seen is { } time ? $"{read} {French.Ago(DateTimeOffset.Now - time)}" : never;
    }

    public async Task LoadReadingsAsync()
    {
        if (areReadingsLoaded) return;
        foreach (var known in await Task.Run(archive.LoadReadings)) readings.TryAdd(known.Character, known);
        areReadingsLoaded = true;
        ShowReadings();
    }

    public void ShowOpenCharacters()
    {
        var open = switcher.Accounts.Select(account => account.Character).ToHashSet();
        foreach (var result in Results)
        {
            result.IsOpen = open.Contains(result.Character);
            result.IsRefused &= !switcher.IsGameInFront;
        }
    }

    public void Dispose()
    {
        options.PropertyChanged -= OnOptionChanged;
        archive.Changed -= OnRead;
        ages.Stop();
        searching?.Cancel();
        watch.Dispose();
    }

    private void OnOptionChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName != nameof(MultiAccountOptions.IsReading)) return;
        if (options.IsReading) watch.Start();
        else watch.Stop();
        ShowNextStep();
    }

    [RelayCommand]
    private void Open(FoundItemViewModel found)
    {
        var result = switcher.GoTo(found.Character);
        ShowOpenCharacters();
        foreach (var other in Results) other.IsRefused = other == found && result == SwitchResult.Refused;
    }

    private void OnRead(CharacterItems items)
    {
        var latest = CharacterReadings.Of(items);
        dispatcher.InvokeAsync(() =>
        {
            readings[latest.Character] = latest;
            ShowReadings();
            if (Picker.Item is { } item) _ = SearchAsync(item);
        });
    }

    private void ShowReadings()
    {
        ShowNextStep();
        ReadingsChanged?.Invoke();
    }

    private void ShowNextStep() => NextStep = !options.IsReading || !areReadingsLoaded ? null
        : readings.Count == 0 ? "Rien n’a encore été lu. Ouvre un inventaire ou une banque dans Dofus."
        : NotSeen is not null && Results.Count == 0 ? "Ouvre les inventaires et banques dans Dofus, et fais-les défiler jusqu’en bas."
        : null;

    private void Clear()
    {
        searching?.Cancel();
        Results.Clear();
        (Status, NotSeen) = (null, null);
        ShowNextStep();
    }

    private async Task SearchAsync(GameItem item)
    {
        searching?.Cancel();
        searching = new();
        var cancellation = searching.Token;
        if (item.IconId is not { } iconId)
        {
            Show([], [], "DofusDB n’a pas d’image pour cet objet.");
            return;
        }
        if (Results.Count == 0) Status = "Recherche…";
        try
        {
            var icon = await icons.GetAsync(iconId, cancellation);
            if (icon is null)
            {
                Show([], [], "L’image de cet objet est illisible.");
                return;
            }
            var (read, found) = await Task.Run(() =>
            {
                var all = archive.LoadAll();
                return (all, ItemSearch.Find(icon, all));
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            var lookalikes = items.OthersWithIcon(item);
            Show(read, [.. found.Take(MostResults).Select(match => new FoundItemViewModel(match, match.IsSure && lookalikes.Count == 0))], LookalikesIn(lookalikes, found.Count));
        }
        catch (OperationCanceledException)
        {
        }
        catch (HttpRequestException)
        {
            Show([], [], "Image de l’objet indisponible : DofusDB ne répond pas.");
        }
    }

    private void Show(IReadOnlyList<CharacterItems> read, IReadOnlyList<FoundItemViewModel> found, string? status)
    {
        var others = read.Select(character => character.Character).Except(found.Select(result => result.Character)).Order(French.Alphabetical).ToList();
        Results.Clear();
        foreach (var result in found) Results.Add(result);
        Status = status;
        NotSeen = others.Count == 0 ? null : $"Pas vu chez {French.List(others)}.";
        ShowNextStep();
        ShowOpenCharacters();
    }

    private void ShowAges()
    {
        foreach (var result in Results) result.Refresh();
    }

    private static string? LookalikesIn(IReadOnlyList<string> names, int found) =>
        names.Count == 0 || found == 0 ? null : $"Même image que {string.Join(", ", names.Take(MostNames))}{(names.Count > MostNames ? "…" : "")}";
}
